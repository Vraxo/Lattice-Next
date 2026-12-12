"""Interactive shell for symbolic-sequence reasoning and reference memory."""

from __future__ import annotations

from collections.abc import Callable

from symbolic_sequence import (
    ConversationResolution,
    ConversationSession,
    DialogueQuestion,
    SequenceEngine,
)


def run_chat(
    input_line: Callable[[str], str],
    output_line: Callable[[str], None],
) -> int:
    """Run an interactive symbolic conversation until the user exits."""
    engine = SequenceEngine()
    session = ConversationSession()
    session.stream = engine.stream

    output_line("Symbolic-sequence · interactive symbolic dialogue")
    output_line("Try symbolic facts: + subject relation value")
    output_line("Ask with: ? subject relation    |    Retract with: - subject relation")
    output_line("Ordinary text is retained for explicit reference learning;")
    output_line("it is not yet understood or answered as open-ended English.")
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
            _show_status(session, engine, output_line)
            continue
        if command == ":history":
            _show_history(session, output_line)
            continue
        if command == ":references":
            _show_references(session, output_line)
            continue
        if command == ":facts":
            _show_facts(engine, output_line)
            continue
        if command == ":stream":
            output_line(" ".join(engine.stream.values()) or "(empty stream)")
            continue
        if command == ":reset":
            engine = SequenceEngine()
            session = ConversationSession()
            session.stream = engine.stream
            output_line("Conversation reset. Facts, references, and history were cleared.")
            continue
        if command.startswith(":"):
            output_line(f"Unknown command: {text}. Enter :help for available commands.")
            continue

        if not session.awaiting_answer and text.startswith(("+", "-", "?")):
            _handle_symbolic_input(engine, text, output_line)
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


def _handle_symbolic_input(
    engine: SequenceEngine,
    text: str,
    output_line: Callable[[str], None],
) -> None:
    before = engine.state.facts()
    try:
        engine.append_user(text)
    except (TypeError, ValueError, RuntimeError) as error:
        output_line(f"Input error: {error}")
        return

    if text.startswith("+"):
        fact = next(
            fact for fact in engine.state.facts()
            if fact.subject == text.split()[1] and fact.relation == text.split()[2]
        )
        response = f"Stored: {fact.subject} {fact.relation} {fact.value}."
        engine.stream.append_turn("assistant", response)
        output_line(f"Lattice › {response}")
        return

    if text.startswith("-"):
        subject, relation = text.split()[1:3]
        existed = any(
            fact.subject == subject and fact.relation == relation
            for fact in before
        )
        response = (
            f"Retracted: {subject} {relation}."
            if existed
            else f"No stored fact matched {subject} {relation}."
        )
        engine.stream.append_turn("assistant", response)
        output_line(f"Lattice › {response}")
        return

    response = engine.generate_response()
    if response is None:
        query = text.split()
        response = f"I don't know a value for {query[1]} {query[2]}."
        engine.stream.append_turn("assistant", response)
    output_line(f"Lattice › {response}")


def _show_help(output_line: Callable[[str], None]) -> None:
    output_line("Symbolic input")
    output_line("  + subject relation value...  Store or replace a fact")
    output_line("  ? subject relation           Retrieve a stored value")
    output_line("  - subject relation           Retract a stored fact")
    output_line("")
    output_line("Conversation commands")
    output_line("  :help        Show this help")
    output_line("  :status      Show conversation state")
    output_line("  :history     Show retained natural-language turns")
    output_line("  :references  Show confirmed phrase references")
    output_line("  :facts       Show stored symbolic facts")
    output_line("  :stream      Show the shared token sequence")
    output_line("  :reset       Start a fresh conversation")
    output_line("  :quit        Exit")
    output_line("")
    output_line("Ordinary English is not interpreted yet. Reference questions require explicit grounding.")


def _show_status(
    session: ConversationSession,
    engine: SequenceEngine,
    output_line: Callable[[str], None],
) -> None:
    output_line(f"Natural-language turns retained: {len(session.history)}")
    output_line(f"Confirmed references: {len(session.references)}")
    output_line(f"Symbolic facts: {len(engine.state.facts())}")
    if session.awaiting_answer and session.pending_question is not None:
        output_line(f"Awaiting clarification: {session.pending_question.kind}")
    else:
        output_line("Awaiting clarification: no")


def _show_history(session: ConversationSession, output_line: Callable[[str], None]) -> None:
    if not session.history:
        output_line("No completed natural-language turns.")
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


def _show_facts(engine: SequenceEngine, output_line: Callable[[str], None]) -> None:
    facts = engine.state.facts()
    if not facts:
        output_line("No symbolic facts have been stored.")
        return

    for fact in facts:
        output_line(f"{fact.subject} — {fact.relation} → {fact.value}")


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
