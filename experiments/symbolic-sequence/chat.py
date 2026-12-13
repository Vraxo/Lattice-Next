"""Interactive shell for symbolic facts, unification, and inference."""

from __future__ import annotations

from collections.abc import Callable


from symbolic_sequence import (
    ConversationResolution,
    ConversationSession,
    DialogueQuestion,
    InferenceEngine,
)


def _paint(text: str, code: str | None, enabled: bool) -> str:
    if not enabled or code is None:
        return text
    return f"\033[{code}m{text}\033[0m"


def _write_response(
    output_line: Callable[[str], None],
    response: str,
    color: bool,
) -> None:
    label = _paint("Lattice ›", "1;32", color)
    output_line(f"{label} {response}")


def run_chat(
    input_line: Callable[[str], str],
    output_line: Callable[[str], None],
    *,
    color: bool = False,
) -> int:
    engine = InferenceEngine()
    session = ConversationSession()
    session.stream = engine.stream

    output_line(_paint("Symbolic-sequence · symbolic inference REPL", "1;36", color))
    output_line("")
    output_line(_paint("Facts", "1;34", color) + "   + parent(Mira, Leo)")
    output_line(_paint("Rules", "1;34", color) + "   :rule grandparent(?x, ?z) <- parent(?x, ?y), parent(?y, ?z)")
    output_line(_paint("Queries", "1;34", color) + "  ? grandparent(Mira, ?who)")
    output_line(_paint(
        "Ordinary English is retained for reference learning, not generally understood.",
        "2",
        color,
    ))
    output_line("Enter :help for commands.")
    output_line("")

    first_prompt = True
    while True:
        if not first_prompt:
            output_line("")
        first_prompt = False

        prompt_label = "clarify › " if session.awaiting_answer else "you › "
        prompt_style = "1;35" if session.awaiting_answer else "1;36"
        prompt = _paint(prompt_label, prompt_style, color)

        try:
            line = input_line(prompt)
        except (EOFError, KeyboardInterrupt):
            output_line("")
            output_line(_paint("Session ended.", "2", color))
            return 0

        text = line.strip()
        if not text:
            continue

        command = text.casefold()
        if command in {":quit", ":exit"}:
            output_line(_paint("Session ended.", "2", color))
            return 0

        if command == ":help":
            _show_help(output_line, color)
            continue

        if command == ":status":
            output_line(_paint(f"Facts: {len(engine.facts())}", "2", color))
            output_line(_paint(f"Rules: {len(engine.rules())}", "2", color))
            output_line(_paint(f"Natural-language turns: {len(session.history)}", "2", color))
            pending = "yes" if session.awaiting_answer else "no"
            output_line(_paint(f"Pending clarification: {pending}", "2", color))
            continue

        if command in {":facts", ":rules"}:
            items = engine.facts() if command == ":facts" else engine.rules()
            for item in items:
                if command == ":facts":
                    output_line(f"{item.predicate}({', '.join(item.arguments)})")
                else:
                    body = ", ".join(
                        f"{part.predicate}({', '.join(part.arguments)})"
                        for part in item.body
                    )
                    output_line(
                        f"{item.head.predicate}({', '.join(item.head.arguments)}) <- {body}"
                    )
            if not items:
                output_line(_paint("No " + command[1:] + ".", "2", color))
            continue

        if command == ":stream":
            output_line(" ".join(engine.stream.values()) or "(empty stream)")
            continue

        if command == ":reset":
            engine = InferenceEngine()
            session = ConversationSession()
            session.stream = engine.stream
            output_line(_paint(
                "Facts, rules, references, and conversation history cleared.",
                "2",
                color,
            ))
            continue

        if command.startswith(":") and not command.startswith(":rule "):
            output_line(_paint(f"Unknown command: {text}. Enter :help.", "1;31", color))
            continue

        try:
            if command.startswith(":rule "):
                added = engine.add_rule(text[len(":rule "):])
                response = "Rule added." if added else "That rule already exists."
                engine.append_user_turn(text)
                engine.append_assistant_turn(response)
                _write_response(output_line, response, color)
            elif text.startswith("+ "):
                added = engine.add_fact(text[2:])
                response = "Fact added." if added else "That fact already exists."
                engine.append_user_turn(text)
                engine.append_assistant_turn(response)
                _write_response(output_line, response, color)
            elif text.startswith("- "):
                removed = engine.retract_fact(text[2:])
                response = "Fact retracted." if removed else "No matching fact."
                engine.append_user_turn(text)
                engine.append_assistant_turn(response)
                _write_response(output_line, response, color)
            elif text.startswith("? "):
                answers = engine.query(text[2:])
                engine.append_user_turn(text)
                if not answers:
                    response = "I don't know."
                elif answers[0]:
                    response = "; ".join(
                        ", ".join(f"{key} = {value}" for key, value in answer.items())
                        for answer in answers
                    )
                else:
                    response = "true"
                engine.append_assistant_turn(response)
                _write_response(output_line, response, color)
            else:
                result = session.answer(text) if session.awaiting_answer else session.receive(text)
                if isinstance(result, DialogueQuestion):
                    _write_response(output_line, result.text, color)
                elif isinstance(result, ConversationResolution):
                    if result.confirmed and result.references:
                        _write_response(
                            output_line,
                            f"Resolved reading: {result.resolved_utterance}",
                            color,
                        )
                    else:
                        _write_response(
                            output_line,
                            "I retained the turn, but cannot interpret it as a general reply.",
                            color,
                        )
        except (TypeError, ValueError, RuntimeError) as error:
            output_line(_paint(f"Input error: {error}", "1;31", color))


def _show_help(
    output_line: Callable[[str], None],
    color: bool = False,
) -> None:
    lines = (
        ("Symbolic notation (not English parsing)", "1;36"),
        ("", None),
        ("  + predicate(term, term)       Add a ground fact", None),
        ("  - predicate(term, term)       Retract a ground fact", None),
        ("  :rule head(?x) <- body(?x)    Add a reusable inference rule", None),
        ("  ? predicate(term, ?variable)  Query with variables", None),
        ("", None),
        ("Inspection: :facts, :rules, :status, :stream, :reset, :help, :quit", None),
        ("Variables begin with ?. Rules use <- and comma-separated body expressions.", "2"),
    )
    for line, style in lines:
        output_line(_paint(line, style, color))


def _supports_color() -> bool:
    """Use ANSI styling only for an interactive terminal that supports it."""
    import os
    import sys

    if "NO_COLOR" in os.environ:
        return False
    if os.environ.get("TERM", "").casefold() == "dumb":
        return False
    return bool(getattr(sys.stdout, "isatty", lambda: False)())


def main() -> int:
    return run_chat(input, print, color=_supports_color())


if __name__ == "__main__":
    raise SystemExit(main())
