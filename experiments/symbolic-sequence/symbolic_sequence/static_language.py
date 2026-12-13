"""Data-driven symbolic parsing and world-grounded text continuation."""

from __future__ import annotations

from dataclasses import dataclass
import json
from pathlib import Path
from typing import Any, Mapping

from .tokens import tokenize


_EDGE_PUNCTUATION = ".,!?;:()[]{}\"'"


@dataclass(frozen=True, slots=True)
class LexicalEntry:
    word: str
    category: str
    meaning: Mapping[str, Any]


@dataclass(frozen=True, slots=True)
class Production:
    name: str
    left: str
    right: tuple[str, ...]
    meaning: Mapping[str, Any]


@dataclass(frozen=True, slots=True)
class ParseNode:
    symbol: str
    production: Production
    children: tuple[ParseNode | LexicalEntry, ...]


@dataclass(frozen=True, slots=True)
class LanguageDerivation:
    """A completed phrase interpretation and the world fact supporting it."""

    predicate: str
    subject: str
    object: str


@dataclass(frozen=True, slots=True)
class LanguageContinuationResult:
    """A supported next token, ambiguity, completion, or insufficient evidence."""

    status: str
    next_symbol: str | None = None
    alternatives: tuple[str, ...] = ()
    derivations: tuple[LanguageDerivation, ...] = ()


class SymbolicLanguageContinuation:
    """Continue raw text using predeclared grammar, lexical data and world facts.

    Nothing is learned or updated at runtime. The grammar and lexicon are
    declarative data, while this class supplies general parsing, semantic
    composition, frame resolution and world-model lookup operations.
    """

    def __init__(self, knowledge: Mapping[str, Any] | None = None) -> None:
        if knowledge is None:
            knowledge = self._load_default_knowledge()
        self._productions, self._by_left, self._lexicon = self._read_knowledge(knowledge)
        self._start_symbol = self._require_string(knowledge, "start_symbol")

        self._verb_frames = {
            (self._require_string(frame, "verb"), self._require_string(frame, "preposition")):
            self._require_string(frame, "predicate")
            for frame in knowledge.get("verb_frames", ())
        }
        self._world_facts = frozenset(
            (
                self._require_string(fact, "predicate"),
                self._require_string(fact, "subject"),
                self._require_string(fact, "object"),
            )
            for fact in knowledge.get("world_facts", ())
        )

        if self._start_symbol not in self._by_left:
            raise ValueError("The start symbol must have at least one production.")

    @classmethod
    def _load_default_knowledge(cls) -> Mapping[str, Any]:
        path = Path(__file__).with_name("english_core.json")
        with path.open("r", encoding="utf-8") as file:
            value = json.load(file)
        if not isinstance(value, dict):
            raise ValueError("The language knowledge file must contain an object.")
        return value

    @classmethod
    def _read_knowledge(
        cls,
        knowledge: Mapping[str, Any],
    ) -> tuple[
        tuple[Production, ...],
        dict[str, tuple[Production, ...]],
        dict[str, tuple[LexicalEntry, ...]],
    ]:
        productions: list[Production] = []
        by_left: dict[str, list[Production]] = {}
        for item in knowledge.get("productions", ()):
            production = Production(
                cls._require_string(item, "name"),
                cls._require_string(item, "left"),
                tuple(cls._require_string_value(symbol, "production symbol") for symbol in item.get("right", ())),
                cls._require_mapping(item.get("meaning"), "production meaning"),
            )
            if not production.right:
                raise ValueError("Empty productions are not supported.")
            productions.append(production)
            by_left.setdefault(production.left, []).append(production)

        lexicon: dict[str, list[LexicalEntry]] = {}
        for item in knowledge.get("lexicon", ()):
            word = cls._require_string(item, "word").casefold()
            category = cls._require_string(item, "category")
            meaning = cls._require_mapping(item.get("meaning"), "lexical meaning")
            lexicon.setdefault(word, []).append(LexicalEntry(word, category, meaning))

        if not productions or not lexicon:
            raise ValueError("Language knowledge requires productions and lexical entries.")

        return (
            tuple(productions),
            {key: tuple(value) for key, value in by_left.items()},
            {key: tuple(value) for key, value in lexicon.items()},
        )

    def continue_text(self, prefix: str) -> LanguageContinuationResult:
        """Derive a continuation from raw text and the static symbolic world model."""
        if not isinstance(prefix, str):
            raise TypeError("Prefix must be a string.")

        prefix_tokens = self._normalize(prefix)
        if not prefix_tokens:
            return LanguageContinuationResult("underdetermined")

        complete = self._supported_derivations(prefix_tokens)
        if complete:
            return LanguageContinuationResult(
                "complete",
                derivations=complete,
            )

        next_symbols: dict[str, list[LanguageDerivation]] = {}
        for word in self._lexicon:
            if word in prefix_tokens:
                # A word may still legitimately repeat, so do not exclude it.
                pass
            candidate_tokens = (*prefix_tokens, word)
            for derivation in self._supported_derivations(candidate_tokens):
                next_symbols.setdefault(word, []).append(derivation)

        if not next_symbols:
            return LanguageContinuationResult("underdetermined")

        if len(next_symbols) > 1:
            return LanguageContinuationResult(
                "ambiguous",
                alternatives=tuple(sorted(next_symbols)),
                derivations=tuple(
                    derivation
                    for values in next_symbols.values()
                    for derivation in values
                ),
            )

        word, derivations = next(iter(next_symbols.items()))
        unique_derivations = tuple(dict.fromkeys(derivations))
        return LanguageContinuationResult(
            "proposed",
            next_symbol=word,
            derivations=unique_derivations,
        )

    def _supported_derivations(
        self,
        tokens: tuple[str, ...],
    ) -> tuple[LanguageDerivation, ...]:
        derivations: list[LanguageDerivation] = []
        for node in self._parse_full(tokens):
            meaning = self._evaluate(node)
            if not isinstance(meaning, dict) or meaning.get("kind") != "clause":
                continue

            verb_phrase = meaning.get("verb_phrase")
            if not isinstance(verb_phrase, dict) or verb_phrase.get("kind") != "verb_phrase":
                continue
            complement = verb_phrase.get("complement")
            if not isinstance(complement, dict) or complement.get("kind") != "prepositional_phrase":
                continue

            verb = verb_phrase.get("lemma")
            preposition = complement.get("relation")
            subject = meaning.get("subject")
            object_value = complement.get("object")
            if not all(isinstance(value, str) and value for value in (verb, preposition, subject, object_value)):
                continue

            predicate = self._verb_frames.get((verb, preposition))
            if predicate is None or (predicate, subject, object_value) not in self._world_facts:
                continue

            derivations.append(LanguageDerivation(predicate, subject, object_value))

        return tuple(dict.fromkeys(derivations))

    def _parse_full(self, tokens: tuple[str, ...]) -> tuple[ParseNode, ...]:
        active: set[tuple[str, int]] = set()

        def parse_symbol(symbol: str, position: int) -> tuple[tuple[int, ParseNode | LexicalEntry], ...]:
            productions = self._by_left.get(symbol)
            if productions is None:
                if position >= len(tokens):
                    return ()
                return tuple(
                    (position + 1, entry)
                    for entry in self._lexicon.get(tokens[position], ())
                    if entry.category == symbol
                )

            key = (symbol, position)
            if key in active:
                return ()
            active.add(key)
            results: list[tuple[int, ParseNode]] = []

            try:
                for production in productions:
                    states: list[tuple[int, tuple[ParseNode | LexicalEntry, ...]]] = [
                        (position, ())
                    ]
                    for child_symbol in production.right:
                        next_states: list[
                            tuple[int, tuple[ParseNode | LexicalEntry, ...]]
                        ] = []
                        for current_position, children in states:
                            for end_position, child in parse_symbol(child_symbol, current_position):
                                next_states.append((end_position, (*children, child)))
                        states = next_states
                        if not states:
                            break

                    results.extend(
                        (
                            end_position,
                            ParseNode(symbol, production, children),
                        )
                        for end_position, children in states
                    )
            finally:
                active.remove(key)

            return tuple(results)

        return tuple(
            node
            for end_position, node in parse_symbol(self._start_symbol, 0)
            if end_position == len(tokens) and isinstance(node, ParseNode)
        )

    def _evaluate(self, node: ParseNode | LexicalEntry) -> Any:
        if isinstance(node, LexicalEntry):
            return dict(node.meaning)

        children = tuple(self._evaluate(child) for child in node.children)
        return self._evaluate_template(node.production.meaning, children)

    @classmethod
    def _evaluate_template(cls, template: Any, children: tuple[Any, ...]) -> Any:
        if isinstance(template, dict):
            if "child" in template:
                index = template["child"]
                if isinstance(index, bool) or not isinstance(index, int) or not 0 <= index < len(children):
                    raise ValueError("A semantic child reference is outside the production.")
                value = children[index]
                field = template.get("field")
                if field is None:
                    return value
                if not isinstance(value, dict) or field not in value:
                    raise ValueError(f"Semantic field is not available: {field}")
                return value[field]

            return {
                key: cls._evaluate_template(value, children)
                for key, value in template.items()
            }

        if isinstance(template, list):
            return [cls._evaluate_template(value, children) for value in template]

        return template

    @classmethod
    def _normalize(cls, text: str) -> tuple[str, ...]:
        return tuple(
            value
            for token in tokenize(text)
            if (value := token.value.strip(_EDGE_PUNCTUATION).casefold())
        )

    @staticmethod
    def _require_string(mapping: Mapping[str, Any], key: str) -> str:
        value = mapping.get(key)
        if not isinstance(value, str) or not value.strip():
            raise ValueError(f"Knowledge field '{key}' must be a non-empty string.")
        return value.strip()

    @staticmethod
    def _require_string_value(value: Any, label: str) -> str:
        if not isinstance(value, str) or not value.strip():
            raise ValueError(f"{label} must be a non-empty string.")
        return value.strip()

    @staticmethod
    def _require_mapping(value: Any, label: str) -> Mapping[str, Any]:
        if not isinstance(value, Mapping):
            raise ValueError(f"{label} must be an object.")
        return value
