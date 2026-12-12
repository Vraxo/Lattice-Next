"""Uniform tokens for text and control markers."""

from __future__ import annotations

from dataclasses import dataclass
import re
from typing import Iterable

_TOKEN_PATTERN = re.compile(r"<[^>\\s]+>|[^\\s]+")


@dataclass(frozen=True, slots=True)
class Token:
    """One item in the sequence; text and control markers share this type."""

    value: str

    def __post_init__(self) -> None:
        if not self.value:
            raise ValueError("Token values cannot be empty.")


def tokenize(text: str) -> tuple[Token, ...]:
    """Split text while preserving protocol markers as individual tokens."""
    if not isinstance(text, str):
        raise TypeError("Text must be a string.")
    return tuple(Token(value) for value in _TOKEN_PATTERN.findall(text))


def render(tokens: Iterable[Token]) -> str:
    """Render a token sequence with single spaces between token values."""
    return " ".join(token.value for token in tokens)
