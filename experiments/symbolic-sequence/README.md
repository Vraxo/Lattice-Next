# Symbolic sequence experiment 0.9

An isolated symbolic sequence learner. The interactive shell exposes the current symbolic fact store and the conversational reference-memory experiment through one terminal session and one append-only token stream.

This remains a narrow, falsifiable research prototype, **not a general conversational English system**. It uses no neural weights, pretrained models, embeddings, corpus lookup, scene-change oracle, or production Lattice code.

## Run

From this directory:

```sh
python -m unittest discover -s tests -v
python demo.py
python demo_active.py
python demo_unpointed.py
python demo_multi.py
python demo_composition.py
python demo_fragments.py
python demo_dialogue.py
python demo_relations.py
python chat.py
```

No third-party packages are required. The experiment is independent of `Lattice.Core`.

## Interactive shell

Run `python chat.py`.

### Symbolic reasoning

The shell exposes the existing `SequenceEngine` directly:

```text
you › + Mira owns a bicycle
Lattice › Stored: Mira owns a bicycle.

you › ? Mira owns
Lattice › a bicycle
```

Supported input:

- `+ subject relation value...` — store or replace a fact.
- `? subject relation` — retrieve its value.
- `- subject relation` — retract a fact.

These are explicit symbolic expressions, not English. The engine does not infer that `Mira owns a bicycle` is a fact from ordinary prose; the operator and role order are part of the experiment's input notation. Unknown queries return an explicit unknown instead of guessing.

### Ordinary conversation

Ordinary text is routed to `ConversationSession`. The session retains turns and can learn phrase references when the speaker explicitly identifies and confirms them. A message such as `hi` is retained, but the shell says plainly that it cannot yet interpret the message or formulate an open-ended reply. It does not invent a greeting response.

### Commands

- `:help` — show available input forms and commands.
- `:status` — show retained natural-language turns, learned references, symbolic fact count, and pending clarification.
- `:history` — show completed natural-language turns.
- `:references` — show confirmed phrase-to-referent mappings.
- `:facts` — show stored symbolic facts.
- `:stream` — inspect the shared append-only token sequence.
- `:reset` — clear facts, references, and conversation history.
- `:quit` — exit.

Commands remain available while a clarification is pending. The symbolic engine and reference session share the same token stream for the lifetime of the shell.

## One sequence for the entire interaction

The stream is a flat array of `Token` values. User utterances, symbolic expressions, assistant output, clarification answers, corrections, and control markers are represented in that same sequence.

## Important limits

- Symbolic facts are entered in explicit `+`, `?`, and `-` notation. The system does not translate ordinary English into those structures.
- Symbolic lookup uses exact subject and relation keys. It does not infer synonyms, morphology, inverse relations, or unstated facts.
- The reference-memory session asks the speaker to identify every back-reference and its earlier referent. It does not autonomously detect pronouns or infer coreference from grammar.
- References are exact lexical sequences, matched case-insensitively with edge punctuation ignored. Inflection, synonymy, paraphrase, and context-dependent meanings are not inferred.
- The system does not interpret arbitrary predicates, answer general factual questions, or generate open-ended English replies.
- Clarification questions are templated. This is a research REPL exposing narrow symbolic mechanisms, not a general chatbot.

The purpose of the shell is to make the current mechanisms directly usable and inspectable without disguising their limitations as conversational intelligence.
