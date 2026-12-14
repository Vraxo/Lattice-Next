"""One conversation owner and one proof-directed assistant token emitter."""

from __future__ import annotations

from collections.abc import Callable, Iterable, Mapping
from dataclasses import dataclass
import json
from typing import Any

from .dialogue_planner import DialoguePlan, DialoguePlanner
from .inference import InferenceEngine
from .static_language import SymbolicLanguageContinuation
from .stream import TokenStream
from .symbolic_continuation import (
    ContinuationDecision,
    Expression,
    SequenceRewriteRule,
    SymbolicContinuation,
    Terminal,
)
from .tokens import Token, render, tokenize, tokenize_text
from .tools import ToolRegistry, ToolResult


@dataclass(frozen=True, slots=True)
class ConversationGeneration:
    """One result from the shared next-token generation loop."""

    status: str
    text: str = ""
    generated_tokens: tuple[Token, ...] = ()
    alternatives: tuple[str, ...] = ()
    response_type: str | None = None


class SymbolicConversationModel:
    """Own the conversation context and emit every assistant reply token-by-token.

    Language interpretation and world reasoning supply symbolic response
    alternatives. They do not append assistant text. Every assistant response
    is expanded by SymbolicContinuation into this model's one shared stream.

    ToolRegistry is environmental infrastructure: it executes only complete
    tool-call markers already present in the stream and appends their results.
    It does not choose tools for the model.
    """

    def __init__(self, language_knowledge: Mapping[str, Any] | None = None) -> None:
        self._language_knowledge = language_knowledge
        self.stream = TokenStream()
        self.knowledge = InferenceEngine(stream=self.stream)
        self.language = SymbolicLanguageContinuation(language_knowledge, inference=self.knowledge)
        self.dialogue = DialoguePlanner(self.language)
        self.tools = ToolRegistry()
        self._continuation: SymbolicContinuation | None = None
        self._generated: list[Token] = []
        self._response_type: str | None = None
        self._last_status = "idle"
        self.last_plan: DialoguePlan | None = None

    @property
    def has_continuation(self) -> bool:
        return self._continuation is not None

    def append_user_turn(self, text: str) -> None:
        """Append user text once to the model's shared conversation stream."""
        self._ensure_idle()
        self._validate_user_text(text)
        self.knowledge.append_user_turn(text)

    def receive(self, text: str) -> None:
        """Append a user turn and let the next-token kernel interpret it lazily."""
        self.append_user_turn(text)
        self.last_plan = None
        self._generated = []
        self._response_type = None
        self._continuation = SymbolicContinuation(
            Expression("ConversationResponse"),
            (),
            knowledge=self.knowledge,
            stream=self.stream,
            rule_provider=self._conversation_rules_for,
        )
        self._last_status = "ready"

    def respond_to(self, text: str) -> ConversationGeneration:
        """Convenience operation: receive a user turn and generate its reply."""
        self.receive(text)
        return self.generate_response()

    def predict_next_token(self) -> ContinuationDecision:
        """Inspect the next token without mutating either model or conversation."""
        if self._continuation is None:
            return ContinuationDecision(self._last_status)
        return self._continuation.predict_next_token()

    def begin_continuation(
        self,
        goal: Expression,
        rules: Iterable[SequenceRewriteRule],
        *,
        rule_provider: Callable[[Expression], Iterable[SequenceRewriteRule]] | None = None,
    ) -> None:
        """Start a general symbolic derivation over the current shared stream."""
        continuation = SymbolicContinuation(
            goal,
            rules,
            knowledge=self.knowledge,
            stream=self.stream,
            rule_provider=rule_provider,
        )
        self.start_continuation(continuation)

    def start_continuation(
        self,
        continuation: SymbolicContinuation,
        *,
        response_type: str = "symbolic-continuation",
    ) -> None:
        """Adopt a domain-backed continuation without taking over its generation."""
        self._ensure_idle()
        if not isinstance(continuation, SymbolicContinuation):
            raise TypeError("A conversation continuation must be SymbolicContinuation.")
        if continuation.stream is not self.stream:
            raise ValueError("A continuation must use the conversation's shared stream.")
        self._generated = []
        self._response_type = response_type
        self._continuation = continuation
        self._last_status = "ready"

    def advance(self) -> ContinuationDecision:
        """Commit exactly one token chosen by the shared symbolic continuation."""
        if self._continuation is None:
            return ContinuationDecision(self._last_status)

        decision = self._continuation.advance()
        if decision.status == "ready":
            if decision.token is None:
                raise RuntimeError("A ready generation decision must contain a token.")
            self._generated.append(decision.token)
            self._last_status = "ready"
        elif decision.status == "complete":
            self._continuation = None
            self._last_status = "complete"
        else:
            self._last_status = decision.status
            self._close_halted_turn()

        return decision

    def generate_response(self, maximum_tokens: int = 256) -> ConversationGeneration:
        """Advance the current reply one token at a time until it stops."""
        if isinstance(maximum_tokens, bool) or not isinstance(maximum_tokens, int) or maximum_tokens < 1:
            raise ValueError("Maximum generated tokens must be a positive integer.")

        while self._continuation is not None:
            if len(self._generated) >= maximum_tokens:
                prediction = self.predict_next_token()
                if prediction.status != "complete":
                    self._last_status = "generation_limit"
                    self._close_halted_turn()
                    break

            decision = self.advance()
            if decision.status != "ready" and decision.status != "complete":
                alternatives = decision.alternatives
                if decision.status == "ambiguous" and self._response_type == "prefix_continuation":
                    alternatives = self._prefix_alternatives()
                    if not alternatives:
                        alternatives = decision.alternatives
                return self._generation_result(decision.status, alternatives)

        return self._generation_result(self._last_status)

    def emit_text(self, text: str) -> ConversationGeneration:
        """Emit an environment-produced textual response through the same kernel."""
        if not isinstance(text, str) or not text.strip():
            raise ValueError("A generated response must be a non-empty string.")
        self._ensure_idle()
        symbols = tuple(token.value for token in tokenize(text))
        self._response_type = "environment_response"
        self._prepare((symbols,), include_assistant_marker=True)
        return self.generate_response()

    def continue_prefix(self, prefix: str) -> ConversationGeneration:
        """Continue a prefix by repeatedly predicting from the growing shared stream."""
        if not isinstance(prefix, str) or not prefix.strip():
            raise ValueError("A continuation prefix must be a non-empty string.")
        self._ensure_idle()
        self.append_user_turn(f":continue {prefix}")

        self.stream.append(Token("<assistant>"))
        self.stream.append_many(tokenize_text(prefix))
        continuation = self.language.continuation_for_prefix(self.stream)
        self.start_continuation(
            continuation,
            response_type="prefix_continuation",
        )
        return self.generate_response()

    def register_tool(
        self,
        name: str,
        handler: Callable[[dict[str, object]], object],
        *,
        required_fields: Iterable[str] = (),
        allowed_fields: Iterable[str] = (),
    ) -> None:
        """Register an environment tool; registration does not make it selectable."""
        self.tools.register(
            name,
            handler,
            required_fields=required_fields,
            allowed_fields=allowed_fields,
        )

    def dispatch_tools(self) -> tuple[ToolResult, ...]:
        """Execute completed calls emitted in assistant turns on the shared stream."""
        if self._continuation is not None:
            raise RuntimeError("Finish assistant generation before dispatching tools.")
        return self.tools.dispatch(self.stream)

    def reset(self) -> None:
        """Clear conversation and mutable reasoning state while preserving tools."""
        self.stream = TokenStream()
        self.knowledge = InferenceEngine(stream=self.stream)
        self.language = SymbolicLanguageContinuation(
            self._language_knowledge,
            inference=self.knowledge,
        )
        self.dialogue = DialoguePlanner(self.language)
        self._continuation = None
        self._generated = []
        self._response_type = None
        self._last_status = "idle"
        self.last_plan = None

    def _prepare(
        self,
        candidates: tuple[tuple[str, ...], ...],
        *,
        include_assistant_marker: bool,
    ) -> None:
        self._generated = []
        self._continuation = None
        unique = tuple(dict.fromkeys(candidate for candidate in candidates if candidate))
        if not unique:
            self._last_status = "blocked"
            return

        goal = Expression("AssistantTurn")
        rules = []
        for index, candidate in enumerate(unique):
            output = (
                ("<assistant>",) if include_assistant_marker else ()
            ) + candidate + ("</turn>",)
            rules.append(SequenceRewriteRule(
                f"surface-realization-{index}",
                goal,
                tuple(Terminal(symbol) for symbol in output),
            ))

        self._continuation = SymbolicContinuation(goal, rules, stream=self.stream)
        self._last_status = "ready"

    def _conversation_rules_for(
        self,
        expression: Expression,
    ) -> tuple[SequenceRewriteRule, ...]:
        """Interpret the stream and expand language using the same token kernel."""
        if expression.name in {"LanguageResponse", "LanguageSymbol"}:
            return self.language.generation_rules_for(expression)

        if expression != Expression("ConversationResponse"):
            return ()

        if self.last_plan is None:
            self.last_plan = self.dialogue.plan(self._latest_user_turn_text())

        plan = self.last_plan
        if self._is_silent_confirmation(plan):
            self._response_type = "suppressed"
            return (
                SequenceRewriteRule(
                    "silent-declarative-turn",
                    expression,
                    (),
                ),
            )

        response_plan = plan
        if plan.goal is not None:
            # Goal understanding is retained, but a tool call must be derived
            # by this kernel rather than selected by a separate action planner.
            response_plan = self.dialogue._unknown_plan(plan.meanings)

        self._response_type = response_plan.response_type
        if response_plan.response_meaning is not None:
            serialized = json.dumps(
                response_plan.response_meaning,
                ensure_ascii=False,
                sort_keys=True,
                separators=(",", ":"),
            )
            return (
                SequenceRewriteRule(
                    "interpret-then-generate-language-response",
                    expression,
                    (Expression("LanguageResponse", (serialized,)),),
                ),
            )

        candidates = self._response_candidates(response_plan)
        if candidates:
            rules = []
            for index, candidate in enumerate(candidates):
                output = (
                    Terminal("<assistant>"),
                    *(Terminal(symbol) for symbol in candidate),
                    Terminal("</turn>"),
                )
                rules.append(
                    SequenceRewriteRule(
                        f"grounded-answer-{index}",
                        expression,
                        output,
                    )
                )
            return tuple(rules)

        unknown = self.dialogue._unknown_plan(response_plan.meanings)
        if unknown.response_meaning is not None:
            serialized = json.dumps(
                unknown.response_meaning,
                ensure_ascii=False,
                sort_keys=True,
                separators=(",", ":"),
            )
            self._response_type = unknown.response_type
            return (
                SequenceRewriteRule(
                    "unknown-response",
                    expression,
                    (Expression("LanguageResponse", (serialized,)),),
                ),
            )

        return ()

    def _response_candidates(self, plan: DialoguePlan) -> tuple[tuple[str, ...], ...]:
        """Tokenize only already-grounded fallback answers."""
        sequences: list[tuple[str, ...]] = []
        for answer in plan.answers:
            symbols = tuple(token.value for token in tokenize_text(answer))
            if symbols:
                sequences.append(self._capitalize(symbols))
        return tuple(dict.fromkeys(sequences))

    @staticmethod
    def _capitalize(symbols: tuple[str, ...]) -> tuple[str, ...]:
        text = render(Token(symbol) for symbol in symbols)
        if not text:
            return ()
        text = text[0].upper() + text[1:]
        return tuple(token.value for token in tokenize_text(text))

    @staticmethod
    def _is_silent_confirmation(plan: DialoguePlan) -> bool:
        return (
            plan.response_type == "confirmation"
            and bool(plan.meanings)
            and all(
                meaning.get("ending", {}).get("sentence_type") == "declarative"
                for meaning in plan.meanings
            )
        )

    def _prefix_alternatives(self) -> tuple[str, ...]:
        """Render complete candidate suffixes after the common emitted prefix."""
        emitted = tuple(
            token.value
            for token in self._generated
            if token.value not in {"<assistant>", "</turn>"}
        )
        return tuple(
            render(Token(value) for value in (*emitted, *candidate))
            for candidate in self.language.prefix_candidates
        )

    def _generation_result(
        self,
        status: str,
        alternatives: tuple[str, ...] = (),
    ) -> ConversationGeneration:
        visible = tuple(
            token for token in self._generated
            if token.value not in {"<assistant>", "</turn>"}
        )
        if status == "complete" and self._response_type == "suppressed":
            status = "suppressed"
        return ConversationGeneration(
            status,
            render(visible),
            tuple(self._generated),
            tuple(alternatives),
            self._response_type,
        )

    def _close_halted_turn(self) -> None:
        """Close a partial assistant turn after ambiguity or a generation limit."""
        values = self.stream.values()
        last_user = max(
            (index for index, value in enumerate(values) if value == "<user>"),
            default=-1,
        )
        last_assistant = max(
            (index for index, value in enumerate(values) if value == "<assistant>"),
            default=-1,
        )
        if last_assistant > last_user and values[-1] != "</turn>":
            self.stream.append(Token("</turn>"))
        self._continuation = None

    def _latest_user_turn_text(self) -> str:
        """Read the latest user utterance from the conversation stream itself."""
        values = self.stream.values()
        start = max(
            (index for index, value in enumerate(values) if value == "<user>"),
            default=-1,
        )
        if start < 0:
            raise RuntimeError("The conversation stream contains no user turn.")
        end = next(
            (
                index
                for index in range(start + 1, len(values))
                if values[index] == "</turn>"
            ),
            len(values),
        )
        return render(Token(value) for value in values[start + 1:end])

    def _ensure_idle(self) -> None:
        if self._continuation is not None:
            raise RuntimeError("Finish the current assistant continuation first.")

    @staticmethod
    def _validate_user_text(text: str) -> None:
        if not isinstance(text, str) or not text.strip():
            raise ValueError("A user turn must contain text.")
        if any(
            token.value.startswith("<") and token.value.endswith(">")
            for token in tokenize(text)
        ):
            raise ValueError("User text cannot contain protocol markers.")
