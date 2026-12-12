# Symbolic sequence experiment 0.1

An isolated experiment in treating an interaction as one append-only sequence and deriving continuations through symbolic state rather than neural weights.

This is a foundation test, **not yet a conversational English system**. The first slice deliberately uses a tiny symbolic input notation so that the sequence mechanism can be tested independently of language acquisition.

## Run

From this directory:

```sh
python -m unittest discover -s tests -v
python demo.py
```

No third-party packages are required. The experiment is independent of `Lattice.Core` and does not change production behavior.

## One sequence for the entire interaction

The stream is a flat array of `Token` values. Text, speaker markers, turn boundaries, tool calls, and tool results all use the same token type.

For example, after two input turns and one generated response, the stream looks like:

```text
<user> + box color red </turn>
<user> ? box color </turn>
<assistant> red </turn>
```

There is no separately stored conversation-turn object model. A turn boundary is just another token in the stream.

The engine appends input tokens once. It does not rebuild or re-tokenize the previous transcript when a new turn arrives. The symbolic fact index is updated from each completed input turn.

## Symbolic continuation

The initial input notation has three generic operations:

| Form | Meaning |
|---|---|
| `+ subject relation value...` | Add or replace a fact |
| `- subject relation` | Retract a fact |
| `? subject relation` | Query a fact |

For example:

```text
+ box color dark red
? box color
```

The continuation engine resolves the query against the symbolic fact index. It does not look up a prewritten answer. It produces the value as a sequence of tokens, one at a time:

```text
<assistant>
dark
red
</turn>
```

A later assertion replaces the earlier value for the same subject and relation. A query for an unknown or retracted fact produces no answer rather than inventing one.

Subjects and relations are open vocabulary. The state mechanism does not have a predefined list of entity types or property names.

## Tool calls are sequence content

A completed tool call is represented inside assistant output:

```text
<assistant>
<tool_call> add {"left":2,"right":3} </tool_call>
</turn>
```

The dispatcher scans the generated assistant sequence for the marker pair. It does not infer a tool intent from a separate intent classifier. The call is rejected unless:

- the marker pair is complete and contained within one assistant turn;
- the tool name is registered;
- the payload is a JSON object;
- required and allowed argument fields match the tool registration.

The result is appended to the same stream:

```text
<tool_result> add 5 </tool_result>
```

This slice tests recognition and dispatch of generated tool-call text. The continuation engine does not yet autonomously decide when to generate a tool call.

## Complexity boundary

The prototype has an intentionally narrow performance claim:

- Appending one token is amortized (O(1)).
- Updating or resolving one indexed fact is average (O(1)).
- Generating a response of (m) tokens is (O(m)).

This does **not** establish that general symbolic reasoning, language understanding, or unrestricted conversation is linear. Those problems are not solved by this prototype. The entire sequence is retained in memory; no attention mechanism or neural weights are used.

## What this establishes

- A single uniform token sequence can represent user turns, assistant continuations, and tool events.
- Continuation can be generated incrementally, with each generated token appended to that same sequence.
- A symbolic index can retain facts across turns without rescanning the transcript.
- Corrections update state, and unknown facts are not guessed.
- Tool calls can be represented and detected as generated sequence content.

## What it does not establish

- It does not understand ordinary English. The `+`, `-`, and `?` notation is a transparent test interface, not the intended user interface.
- It does not learn vocabulary, word boundaries, syntax, or meaning.
- It does not yet resolve natural-language pronouns, infer conversational intent, ask clarification questions, or choose among multiple useful continuations.
- It does not generate tool calls from its own reasoning.
- It is not a transformer in the neural or attention-based sense. "Symbolic sequence model" describes the research hypothesis being tested, not a claim that the transformer problem has been solved.

## Next falsifiable step

Keep this stream and continuation core, then replace the symbolic input notation with an interaction-driven language acquisition mechanism.

The next experiment must demonstrate that the system can infer reusable word/construction meanings from new examples and corrections, then use those acquired meanings in a held-out exchange. The language mechanism must produce candidate interpretations and ask questions when necessary; it must not become a collection of hand-written sentence handlers or canned replies.

The test should be an actual multi-turn interaction, not a set of isolated parser fixtures. The system should be measured on what it inferred, what it remembered, what it could answer, and when it correctly admitted uncertainty.
