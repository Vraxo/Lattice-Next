"""Meaning-directed dialogue planning over static symbolic knowledge."""

from __future__ import annotations

from dataclasses import dataclass
from typing import Any, Mapping

from .static_language import SymbolicLanguageContinuation


@dataclass(frozen=True, slots=True)
class DialoguePlan:
    """A semantic response decision, independent of its surface wording."""

    response_type: str
    meanings: tuple[Mapping[str, Any], ...] = ()
    answers: tuple[str, ...] = ()
    response_meaning: Mapping[str, Any] | None = None


class DialoguePlanner:
    """Choose a response from parsed meaning, evidence, and declared query frames.

    The planner does not learn from dialogue. It composes existing language
    interpretations with the static world model and leaves wording to a renderer.
    """

    def __init__(self, language: SymbolicLanguageContinuation) -> None:
        if not isinstance(language, SymbolicLanguageContinuation):
            raise TypeError("Dialogue planning requires a symbolic language model.")
        self._language = language

    def plan(self, text: str) -> DialoguePlan:
        """Interpret one user turn and derive the most specific supported response."""
        parsed = self._language.parse_text(text)
        if parsed.status in {"empty", "unrecognized", "unsupported"}:
            unresolved_question = self._language.answer_question(text)
            if unresolved_question is not None and unresolved_question.status == "unknown":
                return self._unknown_plan()
            return DialoguePlan("unrecognized")
        if parsed.status == "ambiguous":
            return DialoguePlan("ambiguous", parsed.meanings)
        if not parsed.meanings:
            return DialoguePlan("unrecognized")

        meaning = parsed.meanings[0]
        kind = meaning.get("kind")
        if kind == "wh_question":
            result = self._language.answer_question(text)
            if result is None or result.status == "unknown":
                return self._unknown_plan(parsed.meanings)
            if result.status == "ambiguous":
                return DialoguePlan("ambiguous", parsed.meanings, result.answers)
            if result.status == "complete":
                return DialoguePlan("answer", parsed.meanings, result.answers)
            return DialoguePlan("unrecognized", parsed.meanings)

        if kind in {"clause", "yes_no_question"}:
            truth = self._language.evaluate_meanings(parsed.meanings)
            if truth.status == "true":
                return self._confirmation_plan(parsed.meanings)
            if truth.status == "false":
                return self._negation_plan(parsed.meanings)
            if truth.status == "ambiguous":
                return DialoguePlan("ambiguous", parsed.meanings)
            return self._unknown_plan(parsed.meanings)

        return DialoguePlan("unrecognized", parsed.meanings)

    @staticmethod
    def _confirmation_plan(meanings: tuple[Mapping[str, Any], ...]) -> DialoguePlan:
        return DialoguePlan(
            "confirmation",
            meanings,
            response_meaning={
                "kind": "confirmation_response",
                "response": "affirmative",
                "ending": {
                    "kind": "terminal_punctuation",
                    "mark": ".",
                    "sentence_type": "declarative",
                },
            },
        )

    @staticmethod
    def _negation_plan(meanings: tuple[Mapping[str, Any], ...]) -> DialoguePlan:
        return DialoguePlan(
            "negation",
            meanings,
            response_meaning={
                "kind": "confirmation_response",
                "response": "negative",
                "ending": {
                    "kind": "terminal_punctuation",
                    "mark": ".",
                    "sentence_type": "declarative",
                },
            },
        )

    @staticmethod
    def _unknown_plan(
        meanings: tuple[Mapping[str, Any], ...] = (),
    ) -> DialoguePlan:
        return DialoguePlan(
            "unknown",
            meanings,
            response_meaning={
                "kind": "uncertainty_response",
                "speaker": "first_person",
                "polarity": "negative",
                "verb": "know",
                "ending": {
                    "kind": "terminal_punctuation",
                    "mark": ".",
                    "sentence_type": "declarative",
                },
            },
        )
