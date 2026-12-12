"""Interactive shell for the symbolic-sequence reference-memory experiment."""

from __future__ import annotations

from collections.abc import Callable

from symbolic_sequence import (
    ConversationResolution,
    ConversationSession,
    DialogueQuestion,
)


def run_chat(
    input_line: Callable[[str], str],
    output_line: Callable[[str], None],
) -> int:
    """Run an interactive reference dialogue until the user exits."""
    session = ConversationSession()

    output_line("Symbolic-sequence · interactive dialogue")
    output_line("I can retain turns and learn explicitly confirmed phrase references.")
    output_line("I cannot yet understand arbitrary messages or compose open-ended replies.")
    output_line("Enter :help to see commands.")

    while True:
        prompt = "clarify › " if session.awaiting_answer else "you › "

        try:
            line = input_line(prompt)
        except (EOFError, KeyboardInterrupt):
            output_line("")
            output_line("Conversation ended.")
            return 0

        text = line.strip()
        if not text:
            continue

        command = text.casefold()
        if command in {":quit", ":exit"}:
            output_line("")
            output_line("Conversation ended.")
            return 0
        if command == ":help":
            _show_help(output_line)
            continue
        if command == ":status":
            _show_status(session, output_line)
            continue
        if command == ":history":
            _show_history(session, output_line)
            continue
        if command == ":references":
            _show_references(session, output_line)
            continue
        if command == ":stream":
            output_line(" ".join(session.stream.values()) or "(empty stream)")
            continue
        if command == ":reset":
            session = ConversationSession()
            output_line("Conversation reset. Learned references and history were cleared.")
            continue
        if command.startswith(":"):
            output_line(f"Unknown command: {text}. Enter :help for available commands.")
            continue

        try:
            result = session.answer(text) if session.awaiting_answer else session.receive(text)
        except (TypeError, ValueError, RuntimeError) as error:
            output_line(f"Input error: {error}")
            continue

        if isinstance(result, DialogueQuestion):
            output_line(f"Lattice › {result.text}")
        elif isinstance(result, ConversationResolution):
            _show_resolution(result, output_line)


def _show_help(output_line: Callable[[str], None]) -> None:
    output_line("Commands")
    output_line("  :help        Show this help")
    output_line("  :status      Show conversation state")
    output_line("  :history     Show retained user turns")
    output_line("  :references  Show confirmed phrase references")
    output_line("  :stream      Show the underlying token sequence")
    output_line("  :reset       Start a fresh conversation")
    output_line("  :quit        Exit")
    output_line("")
    output_line("During clarification, answer the question in ordinary text or use a command.")
    output_line("Use yes/no for confirmation and the exact phrase requested for grounding.")


def _show_status(session: ConversationSession, output_line: Callable[[str], None]) -> None:
    output_line(f"Turns retained: {len(session.history)}")
    output_line(f"Confirmed references: {len(session.references)}")
    if session.awaiting_answer and session.pending_question is not None:
        output_line(f"Awaiting clarification: {session.pending_question.kind}")
    else:
        output_line("Awaiting clarification: no")


def _show_history(session: ConversationSession, output_line: Callable[[str], None]) -> None:
    if not session.history:
        output_line("No completed user turns.")
        return

    for index, utterance in enumerate(session.history, start=1):
        output_line(f"{index:>2}. {utterance}")


def _show_references(session: ConversationSession, output_line: Callable[[str], None]) -> None:
    references = session.references
    if not references:
        output_line("No reference mappings have been learned.")
        return

    for alias, referent in references.items():
        output_line(f"{alias} → {referent}")


def _show_resolution(
    result: ConversationResolution,
    output_line: Callable[[str], None],
) -> None:
    if not result.confirmed:
        output_line("Lattice › I couldn't confirm the interpretation, so it remains unresolved.")
    elif result.references:
        output_line(f"Lattice › Resolved reading: {result.resolved_utterance}")
    else:
        output_line("Lattice › I don't know how to reply to that yet.")
        output_line("Lattice › I've retained the turn, but I haven't interpreted its meaning.")


def main() -> int:
    return run_chat(input, print)


if __name__ == "__main__":
    raise SystemExit(main())
