"""First-order symbolic facts, unification, and rule-based inference."""

from __future__ import annotations

import re
from dataclasses import dataclass
from itertools import count
from typing import TypeAlias

from .stream import TokenStream


@dataclass(frozen=True, slots=True)
class Atom:
    predicate: str
    arguments: tuple[str, ...]


@dataclass(frozen=True, slots=True)
class Rule:
    head: Atom
    body: tuple[Atom, ...]


Substitution: TypeAlias = dict[str, str]
_VARIABLE = re.compile(r"\?[A-Za-z_][A-Za-z0-9_]*\Z")
_NAME = re.compile(r"[A-Za-z_][A-Za-z0-9_]*\Z")


def _split_arguments(source: str) -> tuple[str, ...]:
    parts: list[str] = []
    start = 0
    depth = 0
    for index, character in enumerate(source):
        if character == "(":
            depth += 1
        elif character == ")":
            depth -= 1
            if depth < 0:
                raise ValueError("Unbalanced parentheses.")
        elif character == "," and depth == 0:
            parts.append(source[start:index].strip())
            start = index + 1
    if depth != 0:
        raise ValueError("Unbalanced parentheses.")
    parts.append(source[start:].strip())
    return tuple(parts)


def parse_atom(source: str) -> Atom:
    """Parse predicate(term, term), where terms are atoms or ?variables."""
    source = source.strip()
    opening = source.find("(")
    if opening <= 0 or not source.endswith(")"):
        raise ValueError(f"Expected predicate(arguments): {source!r}")
    predicate = source[:opening].strip()
    if not _NAME.fullmatch(predicate):
        raise ValueError(f"Invalid predicate name: {predicate!r}")
    arguments = _split_arguments(source[opening + 1:-1])
    if not arguments or any(
        not (_VARIABLE.fullmatch(term) or _NAME.fullmatch(term))
        for term in arguments
    ):
        raise ValueError(f"Invalid arguments in expression: {source!r}")
    return Atom(predicate, arguments)


def _walk(term: str, substitution: Substitution) -> str:
    while term.startswith("?") and term in substitution:
        next_term = substitution[term]
        if next_term == term:
            break
        term = next_term
    return term


def _unify(left: Atom, right: Atom, substitution: Substitution) -> Substitution | None:
    if left.predicate != right.predicate or len(left.arguments) != len(right.arguments):
        return None
    result = dict(substitution)
    pending = list(zip(left.arguments, right.arguments))
    while pending:
        first, second = pending.pop()
        first = _walk(first, result)
        second = _walk(second, result)
        if first == second:
            continue
        if first.startswith("?"):
            result[first] = second
        elif second.startswith("?"):
            result[second] = first
        else:
            return None
    return result


def _substitute(atom: Atom, substitution: Substitution) -> Atom:
    return Atom(atom.predicate, tuple(_walk(term, substitution) for term in atom.arguments))


def _variables(atom: Atom) -> set[str]:
    return {term for term in atom.arguments if term.startswith("?")}


class InferenceEngine:
    """A small Datalog-style engine with facts, variables, and reusable rules.

    Facts: + parent(Mira, Leo)
    Rules: :rule grandparent(?x, ?z) <- parent(?x, ?y), parent(?y, ?z)
    Queries: ? grandparent(Mira, ?who)
    """

    def __init__(self, stream: TokenStream | None = None) -> None:
        self.stream = stream or TokenStream()
        self._facts: set[Atom] = set()
        self._rules: list[Rule] = []
        self._rule_ids = count()

    def add_fact(self, expression: str) -> bool:
        fact = parse_atom(expression)
        if _variables(fact):
            raise ValueError("Stored facts must contain only concrete terms.")
        previous = len(self._facts)
        self._facts.add(fact)
        return len(self._facts) != previous

    def retract_fact(self, expression: str) -> bool:
        fact = parse_atom(expression)
        if _variables(fact):
            raise ValueError("Retracted facts must contain only concrete terms.")
        if fact not in self._facts:
            return False
        self._facts.remove(fact)
        return True

    def add_rule(self, expression: str) -> bool:
        if "<-" not in expression:
            raise ValueError("A rule must use: head(...) <- body(...).")
        head_text, body_text = expression.split("<-", 1)
        head = parse_atom(head_text)
        body = tuple(parse_atom(part) for part in _split_arguments(body_text))
        if not body:
            raise ValueError("A rule must have at least one body expression.")
        head_variables = _variables(head)
        body_variables = set().union(*(_variables(atom) for atom in body))
        if not head_variables.issubset(body_variables):
            raise ValueError("Every variable in a rule head must occur in its body.")
        rule = Rule(head, body)
        if rule in self._rules:
            return False
        self._rules.append(rule)
        return True

    def query(self, expression: str) -> tuple[Substitution, ...]:
        goal = parse_atom(expression)
        variables = tuple(term for term in goal.arguments if term.startswith("?"))
        answers: list[Substitution] = []
        seen: set[tuple[str, ...]] = set()
        for substitution in self._solve(goal, {}, 0, frozenset()):
            answer = {variable: _walk(variable, substitution) for variable in variables}
            if any(value.startswith("?") for value in answer.values()):
                continue
            key = tuple(answer[variable] for variable in variables)
            if key not in seen:
                seen.add(key)
                answers.append(answer)
        return tuple(answers)

    def facts(self) -> tuple[Atom, ...]:
        return tuple(sorted(self._facts, key=lambda fact: (fact.predicate, fact.arguments)))

    def rules(self) -> tuple[Rule, ...]:
        return tuple(self._rules)

    def _solve(self, goal: Atom, substitution: Substitution, depth: int, ancestors: frozenset[Atom]):
        if depth > 64:
            return
        resolved = _substitute(goal, substitution)
        if resolved in ancestors:
            return
        next_ancestors = ancestors | {resolved}
        for fact in self._facts:
            unified = _unify(resolved, fact, substitution)
            if unified is not None:
                yield unified
        for rule in self._rules:
            fresh = self._fresh_rule(rule)
            unified = _unify(resolved, fresh.head, substitution)
            if unified is not None:
                yield from self._solve_body(fresh.body, unified, depth + 1, next_ancestors)

    def _solve_body(self, goals: tuple[Atom, ...], substitution: Substitution, depth: int, ancestors: frozenset[Atom]):
        if not goals:
            yield substitution
            return
        first = _substitute(goals[0], substitution)
        for result in self._solve(first, substitution, depth, ancestors):
            yield from self._solve_body(goals[1:], result, depth, ancestors)

    def _fresh_rule(self, rule: Rule) -> Rule:
        suffix = next(self._rule_ids)
        variables = set().union(_variables(rule.head), *(_variables(atom) for atom in rule.body))
        renaming = {variable: f"{variable}_{suffix}" for variable in variables}

        def rename(atom: Atom) -> Atom:
            return Atom(atom.predicate, tuple(renaming.get(term, term) for term in atom.arguments))

        return Rule(rename(rule.head), tuple(rename(atom) for atom in rule.body))

    def append_user_turn(self, text: str) -> None:
        self.stream.append_turn("user", text)

    def append_assistant_turn(self, text: str) -> None:
        self.stream.append_turn("assistant", text)
