"""Tiny research prototype for incremental symbolic construction learning.

This is deliberately isolated from Lattice.Core. It learns one reusable
form-to-meaning construction from two grounded observations, then applies it
to unseen combinations and generates surface forms from meanings.
"""

from __future__ import annotations

from dataclasses import dataclass
import re
from typing import Iterable

_TOKEN_PATTERN = re.compile(r"[\w]+|[^\w\s]", re.UNICODE)


def tokenize(text: str) -> tuple[str, ...]:
    return tuple(token.casefold() for token in _TOKEN_PATTERN.findall(text))


def detokenize(tokens: Iterable[str]) -> str:
    parts = list(tokens)
    output = ""
    for token in parts:
        if token in {".", ",", "?", "!", ";", ":"}:
            output = output.rstrip() + token
        elif token in {"'s", "'re", "'ve", "'d", "'ll", "n't"}:
            output = output.rstrip() + token
        else:
            output += (" " if output else "") + token
    return output[:1].upper() + output[1:]


@dataclass(frozen=True)
class Meaning:
    predicate: str
    roles: tuple[tuple[str, str], ...]

    @classmethod
    def create(cls, predicate: str, **roles: str) -> "Meaning":
        return cls(predicate, tuple(sorted(roles.items())))

    def role_map(self) -> dict[str, str]:
        return dict(self.roles)


@dataclass(frozen=True)
class Observation:
    utterance: str
    meaning: Meaning
    grounded_tokens: tuple[tuple[int, str], ...]

    @classmethod
    def create(
        cls,
        utterance: str,
        meaning: Meaning,
        **grounded_tokens: int | str,
    ) -> "Observation":
        tokens = tokenize(utterance)
        grounded: list[tuple[int, str]] = []
        for token, entity in grounded_tokens.items():
            index = int(token)
            if index < 0 or index >= len(tokens):
                raise ValueError(f"Grounded token index {index} is outside the utterance.")
            grounded.append((index, str(entity)))
        return cls(utterance, meaning, tuple(sorted(grounded)))

    def tokens(self) -> tuple[str, ...]:
        return tokenize(self.utterance)

    def grounding_map(self) -> dict[int, str]:
        return dict(self.grounded_tokens)


@dataclass(frozen=True)
class PatternPart:
    literal: str | None = None
    role: str | None = None

    @classmethod
    def word(cls, value: str) -> "PatternPart":
        return cls(literal=value)

    @classmethod
    def slot(cls, role: str) -> "PatternPart":
        return cls(role=role)


@dataclass(frozen=True)
class Construction:
    predicate: str
    role_names: tuple[str, ...]
    pattern: tuple[PatternPart, ...]

    def describe(self) -> str:
        return " ".join(
            f"<{part.role}>" if part.role is not None else str(part.literal)
            for part in self.pattern
        )


class ConstructionLearner:
    """Learns generalized form-meaning pairs from grounded observations."""

    def __init__(self) -> None:
        self.constructions: list[Construction] = []
        self.pending: list[Observation] = []
        self.lexicon: dict[str, dict[str, str]] = {}

    def learn(self, observation: Observation) -> bool:
        """Learn from one observation; return True when a construction is formed."""
        if self._extend_existing(observation):
            return False

        for previous in self.pending:
            construction = self._generalize(previous, observation)
            if construction is not None:
                self._add_lexical_items(previous, construction)
                self._add_lexical_items(observation, construction)
                self.constructions.append(construction)
                self.pending.remove(previous)
                return True

        self.pending.append(observation)
        return False

    def comprehend(self, utterance: str) -> Meaning | None:
        tokens = tokenize(utterance)
        matches: list[Meaning] = []

        for construction in self.constructions:
            if len(tokens) != len(construction.pattern):
                continue

            roles: dict[str, str] = {}
            matched = True
            for token, part in zip(tokens, construction.pattern):
                if part.literal is not None:
                    if token != part.literal:
                        matched = False
                        break
                    continue

                assert part.role is not None
                entity = self.lexicon.get(part.role, {}).get(token)
                if entity is None:
                    matched = False
                    break
                roles[part.role] = entity

            if matched and set(roles) == set(construction.role_names):
                matches.append(Meaning.create(construction.predicate, **roles))

        if len(matches) != 1:
            return None
        return matches[0]

    def produce(self, meaning: Meaning) -> str | None:
        role_values = meaning.role_map()
        for construction in self.constructions:
            if construction.predicate != meaning.predicate:
                continue
            if set(construction.role_names) != set(role_values):
                continue

            tokens: list[str] = []
            for part in construction.pattern:
                if part.literal is not None:
                    tokens.append(part.literal)
                    continue

                assert part.role is not None
                entity = role_values[part.role]
                candidates = sorted(
                    token
                    for token, candidate in self.lexicon.get(part.role, {}).items()
                    if candidate == entity
                )
                if not candidates:
                    tokens = []
                    break
                tokens.append(candidates[0])

            if tokens:
                return detokenize(tokens)

        return None

    def _extend_existing(self, observation: Observation) -> bool:
        """Add newly grounded words when an existing construction fits."""
        meaning_roles = observation.meaning.role_map()
        for construction in self.constructions:
            if construction.predicate != observation.meaning.predicate:
                continue
            if set(construction.role_names) != set(meaning_roles):
                continue

            tokens = observation.tokens()
            if len(tokens) != len(construction.pattern):
                continue

            grounding = observation.grounding_map()
            valid = True
            additions: list[tuple[str, str, str]] = []
            for index, (token, part) in enumerate(zip(tokens, construction.pattern)):
                if part.literal is not None:
                    if token != part.literal:
                        valid = False
                        break
                    continue

                assert part.role is not None
                entity = grounding.get(index)
                if entity is None or meaning_roles.get(part.role) != entity:
                    valid = False
                    break
                additions.append((part.role, token, entity))

            if valid:
                for role, token, entity in additions:
                    self.lexicon.setdefault(role, {})[token] = entity
                return True

        return False

    def _generalize(
        self,
        first: Observation,
        second: Observation,
    ) -> Construction | None:
        if first.meaning.predicate != second.meaning.predicate:
            return None

        first_roles = first.meaning.role_map()
        second_roles = second.meaning.role_map()
        if set(first_roles) != set(second_roles) or not first_roles:
            return None

        first_tokens = first.tokens()
        second_tokens = second.tokens()
        if len(first_tokens) != len(second_tokens):
            return None

        first_grounding = first.grounding_map()
        second_grounding = second.grounding_map()
        first_role_by_entity = {entity: role for role, entity in first_roles.items()}
        second_role_by_entity = {entity: role for role, entity in second_roles.items()}

        pattern: list[PatternPart] = []
        used_roles: set[str] = set()

        for index, (first_token, second_token) in enumerate(zip(first_tokens, second_tokens)):
            if first_token == second_token:
                first_entity = first_grounding.get(index)
                second_entity = second_grounding.get(index)
                if first_entity != second_entity:
                    return None
                pattern.append(PatternPart.word(first_token))
                continue

            first_entity = first_grounding.get(index)
            second_entity = second_grounding.get(index)
            if first_entity is None or second_entity is None:
                return None

            first_role = first_role_by_entity.get(first_entity)
            second_role = second_role_by_entity.get(second_entity)
            if first_role is None or first_role != second_role or first_role in used_roles:
                return None

            used_roles.add(first_role)
            pattern.append(PatternPart.slot(first_role))

        if used_roles != set(first_roles):
            return None

        return Construction(
            first.meaning.predicate,
            tuple(sorted(first_roles)),
            tuple(pattern),
        )

    def _add_lexical_items(self, observation: Observation, construction: Construction) -> None:
        tokens = observation.tokens()
        grounding = observation.grounding_map()
        for index, part in enumerate(construction.pattern):
            if part.role is None:
                continue
            entity = grounding[index]
            self.lexicon.setdefault(part.role, {})[tokens[index]] = entity
