"""Small indexed symbolic state used by continuation reasoning."""

from __future__ import annotations

from collections.abc import Sequence
from dataclasses import dataclass

from .tokens import Token


class UnsupportedInputError(ValueError):
    """Raised when an input turn is outside the experiment's symbolic syntax."""


@dataclass(frozen=True, slots=True)
class Fact:
    subject: str
    relation: str
    value: str


@dataclass(frozen=True, slots=True)
class Query:
    subject: str
    relation: str


class SymbolicState:
    """Stores open-vocabulary subject/relation/value facts.

    Input notation:
      + subject relation value...
      - subject relation
      ? subject relation

    The notation is intentionally small. It isolates sequence continuation
    from English-language acquisition, which is not implemented yet.
    """

    def __init__(self) -> None:
        self._facts: dict[tuple[str, str], Fact] = {}

    def observe(self, tokens: Sequence[Token]) -> Query | None:
        values = tuple(token.value for token in tokens)
        if not values:
            raise UnsupportedInputError("An input turn cannot be empty.")

        operator = values[0]
        if operator == "+":
            if len(values) < 4:
                raise UnsupportedInputError(
                    "A fact must look like: + subject relation value..."
                )
            subject, relation = values[1], values[2]
            value_tokens = values[3:]
            self._validate_atom(subject, "subject")
            self._validate_atom(relation, "relation")
            for value_token in value_tokens:
                self._validate_atom(value_token, "value")
            value = " ".join(value_tokens)
            self._facts[(subject, relation)] = Fact(subject, relation, value)
            return None

        if operator == "-":
            if len(values) != 3:
                raise UnsupportedInputError(
                    "A retraction must look like: - subject relation"
                )
            subject, relation = values[1], values[2]
            self._validate_atom(subject, "subject")
            self._validate_atom(relation, "relation")
            self._facts.pop((subject, relation), None)
            return None

        if operator == "?":
            if len(values) != 3:
                raise UnsupportedInputError(
                    "A query must look like: ? subject relation"
                )
            subject, relation = values[1], values[2]
            self._validate_atom(subject, "subject")
            self._validate_atom(relation, "relation")
            return Query(subject, relation)

        raise UnsupportedInputError(
            "Use '+', '-', or '?' followed by symbolic terms."
        )

    def resolve(self, query: Query) -> str | None:
        fact = self._facts.get((query.subject, query.relation))
        return fact.value if fact is not None else None

    def facts(self) -> tuple[Fact, ...]:
        return tuple(self._facts[key] for key in sorted(self._facts))

    @staticmethod
    def _validate_atom(value: str, name: str) -> None:
        if not value or value.startswith("<") or any(
            character.isspace() for character in value
        ):
            raise UnsupportedInputError(f"Invalid {name}: {value!r}")
