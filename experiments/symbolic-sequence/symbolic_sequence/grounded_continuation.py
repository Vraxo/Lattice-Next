"""Grounded acquisition and continuation of a reusable sentence construction."""

from __future__ import annotations

from dataclasses import dataclass

from .tokens import tokenize


_EDGE_PUNCTUATION = ".,!?;:()[]{}\"'"


@dataclass(frozen=True, slots=True)
class EntitySlot:
    """A semantic participant position discovered by entity alignment."""

    role: str

    def __post_init__(self) -> None:
        if self.role not in ("subject", "object"):
            raise ValueError("Entity slot roles must be subject or object.")


SurfacePart = str | EntitySlot


@dataclass(frozen=True, slots=True)
class GroundedRelationExample:
    """An ordinary utterance paired with a grounded relation fact."""

    utterance: str
    subject: str
    relation: str
    object: str


@dataclass(frozen=True, slots=True)
class SurfaceConstruction:
    """A sentence sequence with entity spans abstracted into semantic slots."""

    parts: tuple[SurfacePart, ...]
    relation: str


@dataclass(frozen=True, slots=True)
class ConstructionQuestion:
    """Confirmation request for a construction induced from two examples."""

    text: str
    construction: SurfaceConstruction


@dataclass(frozen=True, slots=True)
class GroundedContinuationResult:
    """One justified next symbol, competing symbols, or no supported match."""

    status: str
    next_symbol: str | None = None
    alternatives: tuple[str, ...] = ()
    evidence: tuple[str, ...] = ()


class GroundedSequenceContinuation:
    """Acquire one reusable binary sentence construction and continue prefixes.

    The learner receives ordinary sentences and grounded relation facts, not
    token indexes, grammatical roles, or a hand-written sentence template.
    It discovers the participant spans by lexical alignment, abstracts them
    into subject/object slots, and asks the speaker to confirm the construction.

    Once acquired, the same construction can be instantiated from symbolic
    facts to continue a raw text prefix. This is exact symbolic matching, not
    statistical prediction. Unsupported or conflicting continuations are not
    silently guessed.
    """

    def __init__(self) -> None:
        self.construction: SurfaceConstruction | None = None
        self._first: GroundedRelationExample | None = None
        self._second: GroundedRelationExample | None = None
        self._pending: ConstructionQuestion | None = None
        self._facts: list[GroundedRelationExample] = []

    @property
    def awaiting_confirmation(self) -> bool:
        return self._pending is not None

    @property
    def pending_question(self) -> ConstructionQuestion | None:
        return self._pending

    @property
    def facts(self) -> tuple[GroundedRelationExample, ...]:
        return tuple(self._facts)

    def observe(
        self,
        utterance: str,
        subject: str,
        relation: str,
        object: str,
    ) -> ConstructionQuestion | None:
        """Observe a whole sentence and its grounded relation, without a parse."""
        example = GroundedRelationExample(utterance, subject, relation, object)
        surface = self._surface(example)

        if self.awaiting_confirmation:
            raise RuntimeError("Confirm or reject the pending construction first.")

        if self.construction is not None:
            if surface != self.construction.parts or self._normalize_relation(relation) != self.construction.relation:
                return None
            self.add_fact(subject, relation, object)
            return None

        if self._first is None:
            self._first = example
            return None

        first_surface = self._surface(self._first)
        same_relation = self._normalize_relation(self._first.relation) == self._normalize_relation(relation)
        distinct_participants = (
            self._normalize_phrase(self._first.subject) != self._normalize_phrase(subject)
            and self._normalize_phrase(self._first.object) != self._normalize_phrase(object)
        )

        if (
            surface != first_surface
            or not same_relation
            or not distinct_participants
        ):
            self._first = example
            return None

        self._second = example
        construction = SurfaceConstruction(
            first_surface,
            self._normalize_relation(relation),
        )
        self._pending = ConstructionQuestion(
            "Do both sentences express the same relation using this reusable "
            "sentence structure, with the entity phrases filling its two slots?",
            construction,
        )
        return self._pending

    def answer(self, accepted: bool) -> SurfaceConstruction | None:
        """Confirm or reject the induced construction."""
        if not isinstance(accepted, bool):
            raise TypeError("Construction confirmation must be a boolean.")
        if self._pending is None or self._first is None or self._second is None:
            raise RuntimeError("There is no construction awaiting confirmation.")

        construction = self._pending.construction
        first = self._first
        second = self._second
        self._pending = None
        self._first = None
        self._second = None

        if not accepted:
            return None

        self.construction = construction
        self.add_fact(first.subject, first.relation, first.object)
        self.add_fact(second.subject, second.relation, second.object)
        return construction

    def add_fact(self, subject: str, relation: str, object: str) -> None:
        """Add an explicitly supplied fact for the acquired relation."""
        if self.construction is None:
            raise RuntimeError("Acquire a sentence construction before adding facts.")
        normalized_relation = self._normalize_relation(relation)
        if normalized_relation != self.construction.relation:
            raise ValueError("The fact relation does not match the acquired construction.")

        example = GroundedRelationExample("", subject, normalized_relation, object)
        self._validate_phrase(subject, "subject")
        self._validate_phrase(object, "object")
        key = (
            self._normalize_phrase(subject),
            normalized_relation,
            self._normalize_phrase(object),
        )
        if not any(
            (
                self._normalize_phrase(item.subject),
                self._normalize_relation(item.relation),
                self._normalize_phrase(item.object),
            ) == key
            for item in self._facts
        ):
            self._facts.append(example)

    def continue_text(self, prefix: str) -> GroundedContinuationResult:
        """Derive the next word by matching known facts to the acquired surface form."""
        if not isinstance(prefix, str):
            raise TypeError("Prefix must be a string.")
        if self.construction is None:
            return GroundedContinuationResult("underdetermined")

        prefix_tokens = self._normalize_phrase(prefix)
        if not prefix_tokens:
            return GroundedContinuationResult("underdetermined")

        next_symbols: dict[str, list[str]] = {}
        complete: list[str] = []

        for fact in self._facts:
            sentence = self._instantiate(fact)
            if len(prefix_tokens) > len(sentence):
                continue
            if sentence[:len(prefix_tokens)] != prefix_tokens:
                continue

            evidence = self._fact_text(fact)
            if len(prefix_tokens) == len(sentence):
                complete.append(evidence)
                continue

            next_symbol = sentence[len(prefix_tokens)]
            next_symbols.setdefault(next_symbol, []).append(evidence)

        alternatives = list(next_symbols)
        if complete:
            alternatives.append("<complete>")

        if not alternatives:
            return GroundedContinuationResult("underdetermined")

        if len(alternatives) > 1:
            return GroundedContinuationResult(
                "ambiguous",
                alternatives=tuple(sorted(alternatives)),
                evidence=tuple(
                    evidence
                    for values in next_symbols.values()
                    for evidence in values
                ) + tuple(complete),
            )

        if complete:
            return GroundedContinuationResult(
                "complete",
                evidence=tuple(complete),
            )

        next_symbol = alternatives[0]
        return GroundedContinuationResult(
            "proposed",
            next_symbol=next_symbol,
            evidence=tuple(next_symbols[next_symbol]),
        )

    def _instantiate(self, fact: GroundedRelationExample) -> tuple[str, ...]:
        if self.construction is None:
            return ()

        subject = self._normalize_phrase(fact.subject)
        object = self._normalize_phrase(fact.object)
        result: list[str] = []
        for part in self.construction.parts:
            if isinstance(part, EntitySlot):
                result.extend(subject if part.role == "subject" else object)
            else:
                result.append(part)
        return tuple(result)

    @classmethod
    def _surface(cls, example: GroundedRelationExample) -> tuple[SurfacePart, ...]:
        cls._validate_phrase(example.subject, "subject")
        cls._validate_phrase(example.object, "object")
        relation = cls._normalize_relation(example.relation)
        if not relation:
            raise ValueError("A relation label is required.")

        tokens = cls._normalize_phrase(example.utterance)
        subject = cls._normalize_phrase(example.subject)
        object = cls._normalize_phrase(example.object)
        if not tokens:
            raise ValueError("An utterance must contain words.")

        subject_start = cls._unique_span(tokens, subject, "subject")
        object_start = cls._unique_span(tokens, object, "object")
        subject_range = set(range(subject_start, subject_start + len(subject)))
        object_range = set(range(object_start, object_start + len(object)))
        if subject_range & object_range:
            raise ValueError("Subject and object phrases cannot overlap.")

        replacements = {
            subject_start: (len(subject), EntitySlot("subject")),
            object_start: (len(object), EntitySlot("object")),
        }
        parts: list[SurfacePart] = []
        index = 0
        while index < len(tokens):
            replacement = replacements.get(index)
            if replacement is None:
                parts.append(tokens[index])
                index += 1
            else:
                span_length, slot = replacement
                parts.append(slot)
                index += span_length

        return tuple(parts)

    @classmethod
    def _unique_span(
        cls,
        tokens: tuple[str, ...],
        phrase: tuple[str, ...],
        label: str,
    ) -> int:
        matches = [
            index
            for index in range(len(tokens) - len(phrase) + 1)
            if tokens[index:index + len(phrase)] == phrase
        ]
        if len(matches) != 1:
            raise ValueError(
                f"The {label} phrase must occur exactly once in the utterance."
            )
        return matches[0]

    @classmethod
    def _normalize_phrase(cls, value: str) -> tuple[str, ...]:
        if not isinstance(value, str):
            raise TypeError("Utterance and entity phrases must be strings.")
        return tuple(
            token.value.strip(_EDGE_PUNCTUATION).casefold()
            for token in tokenize(value)
            if token.value.strip(_EDGE_PUNCTUATION)
        )

    @classmethod
    def _validate_phrase(cls, value: str, label: str) -> None:
        if not cls._normalize_phrase(value):
            raise ValueError(f"The {label} phrase cannot be empty.")

    @staticmethod
    def _normalize_relation(value: str) -> str:
        if not isinstance(value, str):
            raise TypeError("Relation labels must be strings.")
        return value.strip().casefold()

    @staticmethod
    def _fact_text(fact: GroundedRelationExample) -> str:
        return (
            f"{fact.relation}("
            f"{GroundedSequenceContinuation._normalize_phrase(fact.subject)!r}, "
            f"{GroundedSequenceContinuation._normalize_phrase(fact.object)!r})"
        )
