"""Interactive shell for symbolic facts, unification, and inference."""
from __future__ import annotations
from collections.abc import Callable
from symbolic_sequence import ConversationResolution, ConversationSession, DialogueQuestion, InferenceEngine

def run_chat(input_line: Callable[[str], str], output_line: Callable[[str], None]) -> int:
    engine = InferenceEngine()
    session = ConversationSession()
    session.stream = engine.stream
    output_line("Symbolic-sequence · symbolic inference REPL")
    output_line("Facts:   + parent(Mira, Leo)")
    output_line("Rules:   :rule grandparent(?x, ?z) <- parent(?x, ?y), parent(?y, ?z)")
    output_line("Queries: ? grandparent(Mira, ?who)")
    output_line("Ordinary English is retained for reference learning, not generally understood.")
    output_line("Enter :help for commands.")
    while True:
        try: line = input_line("clarify › " if session.awaiting_answer else "you › ")
        except (EOFError, KeyboardInterrupt):
            output_line("")
            output_line("Session ended.")
            return 0
        text = line.strip()
        if not text: continue
        command = text.casefold()
        if command in {":quit", ":exit"}:
            output_line("")
            output_line("Session ended.")
            return 0
        if command == ":help":
            _show_help(output_line)
            continue
        if command == ":status":
            output_line(f"Facts: {len(engine.facts())}")
            output_line(f"Rules: {len(engine.rules())}")
            output_line(f"Natural-language turns: {len(session.history)}")
            output_line(f"Pending clarification: {'yes' if session.awaiting_answer else 'no'}")
            continue
        if command in {":facts", ":rules"}:
            items = engine.facts() if command == ":facts" else engine.rules()
            for item in items:
                if command == ":facts": output_line(f"{item.predicate}({', '.join(item.arguments)})")
                else:
                    body = ", ".join(f"{x.predicate}({', '.join(x.arguments)})" for x in item.body)
                    output_line(f"{item.head.predicate}({', '.join(item.head.arguments)}) <- {body}")
            if not items: output_line("No " + command[1:] + ".")
            continue
        if command == ":stream":
            output_line(" ".join(engine.stream.values()) or "(empty stream)")
            continue
        if command == ":reset":
            engine = InferenceEngine()
            session = ConversationSession()
            session.stream = engine.stream
            output_line("Facts, rules, references, and conversation history cleared.")
            continue
        if command.startswith(":") and not command.startswith(":rule "):
            output_line(f"Unknown command: {text}. Enter :help.")
            continue
        try:
            if command.startswith(":rule "):
                added = engine.add_rule(text[len(":rule "):])
                response = "Rule added." if added else "That rule already exists."
                engine.append_user_turn(text)
                engine.append_assistant_turn(response)
                output_line(f"Lattice › {response}")
            elif text.startswith("+ "):
                added = engine.add_fact(text[2:])
                response = "Fact added." if added else "That fact already exists."
                engine.append_user_turn(text)
                engine.append_assistant_turn(response)
                output_line(f"Lattice › {response}")
            elif text.startswith("- "):
                removed = engine.retract_fact(text[2:])
                response = "Fact retracted." if removed else "No matching fact."
                engine.append_user_turn(text)
                engine.append_assistant_turn(response)
                output_line(f"Lattice › {response}")
            elif text.startswith("? "):
                answers = engine.query(text[2:])
                engine.append_user_turn(text)
                if not answers: response = "I don't know."
                elif answers[0]:
                    response = "; ".join(", ".join(f"{k} = {v}" for k, v in answer.items()) for answer in answers)
                else: response = "true"
                engine.append_assistant_turn(response)
                output_line(f"Lattice › {response}")
            else:
                result = session.answer(text) if session.awaiting_answer else session.receive(text)
                if isinstance(result, DialogueQuestion): output_line(f"Lattice › {result.text}")
                elif isinstance(result, ConversationResolution):
                    if result.confirmed and result.references:
                        output_line(f"Lattice › Resolved reading: {result.resolved_utterance}")
                    else: output_line("Lattice › I retained the turn, but cannot interpret it as a general reply.")
        except (TypeError, ValueError, RuntimeError) as error:
            output_line(f"Input error: {error}")

def _show_help(output_line: Callable[[str], None]) -> None:
    for line in (
        "Symbolic notation (not English parsing)",
        "  + predicate(term, term)       Add a ground fact",
        "  - predicate(term, term)       Retract a ground fact",
        "  :rule head(?x) <- body(?x)    Add a reusable inference rule",
        "  ? predicate(term, ?variable)  Query with variables",
        "",
        "Inspection: :facts, :rules, :status, :stream, :reset, :help, :quit",
        "Variables begin with ?. Rules use <- and comma-separated body expressions.",
    ): output_line(line)

def main() -> int:
    return run_chat(input, print)

if __name__ == "__main__":
    raise SystemExit(main())
