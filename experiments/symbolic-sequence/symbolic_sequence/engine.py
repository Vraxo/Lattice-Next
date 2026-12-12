"""Token-by-token continuation over one shared symbolic conversation stream."""

from __future__ import annotations

from .state import SymbolicState, UnsupportedInputError
from .stream import TokenStream
from .tokens import Token, render, tokenize


class SequenceEngine:
    """Append turns and derive assistant continuations from symbolic state.

    The engine does not keep a separate list of conversation turns. User text,
    assistant output, and protocol markers all live in the same TokenStream.
    """

    def __init__(self) -> None:
        self.stream = TokenStream()
        self.state = SymbolicState()
        self._continuation: tuple[Token, ...] = ()
        self._continuation_index = 0

    @property
    def has_continuation(self) -> bool:
        return self._continuation_index < len(self._continuation)

    def append_user(self, text: str) -> None:
        """Append one user turn and derive a continuation when it asks a query."""
        if self.has_continuation:
            raise RuntimeError("Finish the current assistant continuation first.")

        user_tokens = tokenize(text)
        if any(
            token.value.startswith("<") and token.value.endswith(">")
            for token in user_tokens
        ):
            raise UnsupportedInputError("User text cannot contain protocol markers.")

        query = self.state.observe(user_tokens)
        self.stream.append_turn_tokens("user", user_tokens)

        if query is None:
            self._continuation = ()
            self._continuation_index = 0
            return

        value = self.state.resolve(query)
        if value is None:
            self._continuation = ()
            self._continuation_index = 0
            return

        self._continuation = (
            Token("<assistant>"),
            *tokenize(value),
            Token("</turn>"),
        )
        self._continuation_index = 0

    def predict_next_token(self) -> Token | None:
        """Return the next symbolically justified token without appending it."""
        if not self.has_continuation:
            return None
        return self._continuation[self._continuation_index]

    def continue_one(self) -> Token | None:
        """Generate exactly one token and append it to the shared stream."""
        token = self.predict_next_token()
        if token is None:
            return None

        self.stream.append(token)
        self._continuation_index += 1
        return token

    def generate_response(self) -> str | None:
        """Complete the current continuation and return its generated text."""
        if not self.has_continuation:
            return None

        generated: list[Token] = []
        while self.has_continuation:
            token = self.continue_one()
            if token is not None:
                generated.append(token)

        return render(generated[1:-1])
