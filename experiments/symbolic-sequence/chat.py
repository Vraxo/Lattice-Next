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

    output_line("Symbolic-sequence · interactive reference dialogue")
    output_line("This experiment remembers and corrects explicitly grounded phrase references.")
    output_line("It does not yet understand arbitrary English or generate open-ended replies.")
    output_line("Enter :help for commands or :quit to exit.")

    while True:
        prompt = "clarification › " if session.awaiting_answer else "you › "

        try:
            line = input_line(prompt)
        except (EOFError, KeyboardInterrupt):
            output_line("Conversation ended.")
            return 0

        text = line.strip()
        if not text:
            continue

        command = text.casefold()
        if command in {":quit", ":exit"}:
            output_line("Conversation ended.")
            return 0
        if command == ":help":
            output_line("Commands: :help, :references, :stream, :quit")
            output_line("When asked a clarification, answer with yes/no or the exact phrase requested.")
            continue
        if command == ":references":
            if session.references:
                for alias, referent in session.references.items():
                    output_line(f"{alias} → {referent}")
            else:
                output_line("No reference mappings have been learned.")
            continue
        if command == ":stream":
            output_line(" ".join(session.stream.values()) or "(empty stream)")
            continue

        try:
            result = session.answer(text) if session.awaiting_answer else session.receive(text)
        except (TypeError, ValueError, RuntimeError) as error:
            output_line(f"Input error: {error}")
            continue

        if isinstance(result, DialogueQuestion):
            output_line(f"Lattice › {result.text}")
        elif isinstance(result, ConversationResolution):
            if result.confirmed and result.references:
                output_line(f"Lattice › Resolved reading: {result.resolved_utterance}")
            elif result.confirmed:
                output_line("Lattice › I've retained that turn in the conversation context.")
            else:
                output_line("Lattice › I couldn't confirm that reading, so I've left it unresolved.")


def main() -> int:
    return run_chat(input, print)


if __name__ == "__main__":
    raise SystemExit(main())
