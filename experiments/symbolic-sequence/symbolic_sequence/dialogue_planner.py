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

    def __init__(self, language: SymbolicLanguageContinuation) -> None:
        if not isinstance(language, SymbolicLanguageContinuation):
            raise TypeError("Dialogue planning requires a symbolic language model.")
        self._language = language
        self._salient_entity: str | None = None

    def reset(self) -> None:
        """Clear temporary discourse references without changing static knowledge."""
        self._salient_entity = None

    def plan(self, text: str) -> DialoguePlan:
        """Interpret one user turn using temporary discourse reference state."""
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

        meanings = tuple(self._resolve_references(meaning) for meaning in parsed.meanings)
        if any(meaning is None for meaning in meanings):
            return DialoguePlan("unrecognized", parsed.meanings)
        resolved_meanings = tuple(meaning for meaning in meanings if meaning is not None)
        meaning = resolved_meanings[0]
        kind = meaning.get("kind")

        if kind == "wh_question":
            result = self._language.answer_question_meaning(meaning)
            if result.status == "unknown":
                return self._unknown_plan(resolved_meanings)
            if result.status == "ambiguous":
                return DialoguePlan("ambiguous", resolved_meanings, result.answers)
            if result.status == "complete":
                return DialoguePlan("answer", resolved_meanings, result.answers)
            return DialoguePlan("unrecognized", resolved_meanings)

        if kind in {"clause", "yes_no_question"}:
            truth = self._language.evaluate_meanings(resolved_meanings)
            if truth.status == "true":
                plan = self._confirmation_plan(resolved_meanings)
            elif truth.status == "false":
                plan = self._negation_plan(resolved_meanings)
            elif truth.status == "ambiguous":
                plan = DialoguePlan("ambiguous", resolved_meanings)
            else:
                plan = self._unknown_plan(resolved_meanings)
            self._remember_subject(meaning)
            return plan

        return DialoguePlan("unrecognized", resolved_meanings)

    def _resolve_references(self, value: Any) -> Any:
        if isinstance(value, Mapping):
            resolved = {
                key: self._resolve_references(item)
                for key, item in value.items()
            }
            if value.get("reference") == "salient":
                if self._salient_entity is None:
                    return None
                resolved["value"] = self._salient_entity
                resolved.pop("reference", None)
            return resolved
        if isinstance(value, list):
            return [self._resolve_references(item) for item in value]
        return value

    def _remember_subject(self, meaning: Mapping[str, Any]) -> None:
        subject = meaning.get("subject")
        if not isinstance(subject, Mapping):
            return
        value = subject.get("value")
        if isinstance(value, str) and value and subject.get("reference") != "salient":
            self._salient_entity = value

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
