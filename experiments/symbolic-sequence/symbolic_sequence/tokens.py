"""Uniform tokens for text and control markers."""

from __future__ import annotations

from dataclasses import dataclass
from collections.abc import Iterable


@dataclass(frozen=True, slots=True)
class Token:
    """One item in the sequence; text and control markers share this type."""

    value: str

    def __post_init__(self) -> None:
        if not self.value:
            raise ValueError("Token values cannot be empty.")


def tokenize(text: str) -> tuple[Token, ...]:
    """Split on whitespace while preserving protocol markers as single tokens."""
    if not isinstance(text, str):
        raise TypeError("Text must be a string.")
    return tuple(Token(value) for value in text.split())


def render(tokens: Iterable[Token]) -> str:
    """Render a token sequence with single spaces between token values."""
    return " ".join(token.value for token in tokens)
