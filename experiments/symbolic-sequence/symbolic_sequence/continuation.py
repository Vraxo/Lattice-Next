"""One symbolic next-token operation for text and conversational streams.

This is an empirical baseline, not a natural-language understanding system.
"""

from __future__ import annotations

from collections import Counter
from collections.abc import Iterable
from dataclasses import dataclass

from .tokens import Token


END_OF_SEQUENCE = "<|end|>"
END_OF_TURN = "</turn>"


@dataclass(frozen=True, slots=True)
class TokenPrediction:
    """The strongest observed next-token candidate for a context."""

    token: Token
    occurrences: int
    context_length: int


@dataclass(frozen=True, slots=True)
class ContinuationResult:
    """Tokens generated from a prefix and the reason generation stopped."""

    tokens: tuple[Token, ...]
    stopped: bool
    exhausted: bool
    limit_reached: bool

    @property
    def text(self) -> str:
        return " ".join(token.value for token in self.tokens)


class SequenceContinuationModel:
    """Learn observed token transitions and continue any compatible sequence.

    Text, speaker markers, and turn boundaries are all ordinary sequence
    symbols here. There is deliberately no separate dialogue-generation path.
    """

    def __init__(self, maximum_context: int = 8) -> None:
        if (
            isinstance(maximum_context, bool)
            or not isinstance(maximum_context, int)
            or not 0 <= maximum_context <= 64
        ):
            raise ValueError("Maximum context must be an integer from 0 to 64.")

        self.maximum_context = maximum_context
        self._transitions: dict[tuple[str, ...], Counter[str]] = {}
        self._observed_tokens = 0

    @property
    def observed_tokens(self) -> int:
        return self._observed_tokens

    @property
    def context_count(self) -> int:
        return len(self._transitions)

    def observe(self, sequence: Iterable[Token]) -> None:
        """Learn transitions within one complete sequence.

        Each observation is independent: no transition is created between
        the end of one call and the beginning of the next.
        """
        tokens = tuple(sequence)
        if not tokens:
            raise ValueError("An observed sequence must contain at least one token.")
        if any(not isinstance(token, Token) for token in tokens):
            raise TypeError("Observed sequences must contain Token instances.")

        values = [token.value for token in tokens]
        if values[-1] != END_OF_SEQUENCE:
            values.append(END_OF_SEQUENCE)

        for index, next_value in enumerate(values):
            longest_context = min(self.maximum_context, index)
            for context_length in range(longest_context, -1, -1):
                start = index - context_length
                context = tuple(values[start:index]) if context_length else ()
                distribution = self._transitions.setdefault(context, Counter())
                distribution[next_value] += 1

        self._observed_tokens += len(values)

    def predict_next(self, context: Iterable[Token]) -> TokenPrediction | None:
        """Predict from the most specific context with an observed continuation.

        Ties are resolved lexically, making this baseline deterministic and
        reproducible. An unknown context with no backoff evidence returns None.
        """
        values = self._values(context)
        longest_context = min(self.maximum_context, len(values))

        for context_length in range(longest_context, -1, -1):
            if values and context_length == 0:
                break

            start = len(values) - context_length
            key = tuple(values[start:]) if context_length else ()
            distribution = self._transitions.get(key)
            if not distribution:
                continue

            next_value, occurrences = min(
                distribution.items(),
                key=lambda item: (-item[1], item[0]),
            )
            return TokenPrediction(
                token=Token(next_value),
                occurrences=occurrences,
                context_length=context_length,
            )

        return None

    def continue_from(
        self,
        prefix: Iterable[Token],
        max_tokens: int = 128,
        stop_tokens: Iterable[str] = (END_OF_TURN, END_OF_SEQUENCE),
    ) -> ContinuationResult:
        """Continue a prefix using the same operation for text or dialogue.

        Stop markers are included in the returned token sequence so callers
        can inspect the exact generated boundary.
        """
        if (
            isinstance(max_tokens, bool)
            or not isinstance(max_tokens, int)
            or max_tokens < 1
        ):
            raise ValueError("The token limit must be a positive integer.")

        context = list(prefix)
        if any(not isinstance(token, Token) for token in context):
            raise TypeError("The continuation prefix must contain Token instances.")

        stop_values = frozenset(stop_tokens)
        if any(not isinstance(value, str) or not value for value in stop_values):
            raise ValueError("Stop markers must be non-empty strings.")

        generated: list[Token] = []
        for _ in range(max_tokens):
            prediction = self.predict_next(context)
            if prediction is None:
                return ContinuationResult(
                    tokens=tuple(generated),
                    stopped=False,
                    exhausted=True,
                    limit_reached=False,
                )

            token = prediction.token
            generated.append(token)
            context.append(token)

            if token.value in stop_values:
                return ContinuationResult(
                    tokens=tuple(generated),
                    stopped=True,
                    exhausted=False,
                    limit_reached=False,
                )

        return ContinuationResult(
            tokens=tuple(generated),
            stopped=False,
            exhausted=False,
            limit_reached=True,
        )

    @staticmethod
    def _values(context: Iterable[Token]) -> tuple[str, ...]:
        tokens = tuple(context)
        if any(not isinstance(token, Token) for token in tokens):
            raise TypeError("A sequence context must contain Token instances.")
        return tuple(token.value for token in tokens)
