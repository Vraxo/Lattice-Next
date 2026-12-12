"""Detect and execute completed tool-call markers inside generated text."""

from __future__ import annotations

from collections.abc import Callable, Iterable
from dataclasses import dataclass
import json

from .stream import TokenStream
from .tokens import Token


class ToolCallError(ValueError):
    """Raised when a generated tool call is invalid or cannot be executed."""


@dataclass(frozen=True, slots=True)
class ToolResult:
    name: str
    value: object


@dataclass(frozen=True, slots=True)
class Tool:
    name: str
    handler: Callable[[dict[str, object]], object]
    required_fields: frozenset[str]
    allowed_fields: frozenset[str]


class ToolRegistry:
    """Dispatch only explicit, complete calls emitted in assistant turns."""

    def __init__(self) -> None:
        self._tools: dict[str, Tool] = {}
        self._processed_starts: set[int] = set()

    def register(
        self,
        name: str,
        handler: Callable[[dict[str, object]], object],
        *,
        required_fields: Iterable[str] = (),
        allowed_fields: Iterable[str] = (),
    ) -> None:
        if not name or any(character.isspace() for character in name):
            raise ValueError("Tool names must be non-empty single tokens.")
        if name in self._tools:
            raise ValueError(f"Tool is already registered: {name}")

        required = frozenset(required_fields)
        allowed = frozenset(allowed_fields)
        if not required.issubset(allowed):
            raise ValueError("Required fields must be included in allowed fields.")

        self._tools[name] = Tool(name, handler, required, allowed)

    def dispatch(self, stream: TokenStream) -> tuple[ToolResult, ...]:
        """Scan existing assistant output and append results to the same stream."""
        original_length = len(stream)
        results: list[ToolResult] = []
        in_assistant_turn = False
        index = 0

        while index < original_length:
            value = stream[index].value

            if value == "<assistant>":
                in_assistant_turn = True
                index += 1
                continue
            if value == "<user>" or value == "</turn>":
                in_assistant_turn = False
                index += 1
                continue
            if value != "<tool_call>" or not in_assistant_turn:
                index += 1
                continue

            start = index
            end = self._find_end(stream, index + 1, original_length)
            if end is None:
                break
            if start in self._processed_starts:
                index = end + 1
                continue

            result = self._execute(stream, index + 1, end)
            self._processed_starts.add(start)
            results.append(result)
            payload = json.dumps(
                result.value,
                ensure_ascii=False,
                separators=(",", ":"),
            )
            stream.append_many((
                Token("<tool_result>"),
                Token(result.name),
                Token(payload),
                Token("</tool_result>"),
            ))
            index = end + 1

        return tuple(results)

    @staticmethod
    def _find_end(
        stream: TokenStream,
        start: int,
        limit: int,
    ) -> int | None:
        for index in range(start, limit):
            value = stream[index].value
            if value == "</tool_call>":
                return index
            if value in {"<assistant>", "<user>", "</turn>"}:
                return None
        return None

    def _execute(
        self,
        stream: TokenStream,
        start: int,
        end: int,
    ) -> ToolResult:
        values = [stream[index].value for index in range(start, end)]
        if len(values) < 2:
            raise ToolCallError("A tool call needs a name and a JSON object.")

        name = values[0]
        tool = self._tools.get(name)
        if tool is None:
            raise ToolCallError(f"Unknown tool: {name}")

        try:
            arguments = json.loads(" ".join(values[1:]))
        except json.JSONDecodeError as error:
            raise ToolCallError(f"Invalid JSON for tool {name}: {error.msg}") from error

        if not isinstance(arguments, dict):
            raise ToolCallError("Tool arguments must be a JSON object.")

        supplied = frozenset(arguments)
        missing = tool.required_fields - supplied
        unexpected = supplied - tool.allowed_fields
        if missing:
            raise ToolCallError(
                f"Missing required fields for {name}: {', '.join(sorted(missing))}"
            )
        if unexpected:
            raise ToolCallError(
                f"Unexpected fields for {name}: {', '.join(sorted(unexpected))}"
            )

        try:
            value = tool.handler(arguments)
            json.dumps(value, ensure_ascii=False)
        except Exception as error:
            raise ToolCallError(f"Tool {name} failed: {error}") from error

        return ToolResult(name, value)
