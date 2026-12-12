# Symbolic sequence experiment 0.9

An isolated symbolic sequence learner. The interaction lives in one append-only token stream. The conversational reference-memory experiment can ask what a phrase refers to, retain the link across turns, check a later interpretation, and accept a correction.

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

Run `python chat.py` for an interactive reference-memory session.

The shell provides a readable distinction between ordinary turns and clarification answers. A message such as `hi` is retained, but the shell explicitly says that it cannot yet interpret the message or formulate an open-ended reply. It does not invent a greeting response.

Commands:

- `:help` — show available commands.
- `:status` — show completed turns, learned references, and pending clarification.
- `:history` — show completed user utterances.
- `:references` — show confirmed phrase-to-referent mappings.
- `:stream` — inspect the underlying append-only token sequence.
- `:reset` — discard the current session and start a fresh one.
- `:quit` — exit.

Commands remain available while a clarification is pending. The shell keeps one `ConversationSession` alive until reset or exit.

This is an improved front-end for the existing experiment, not an open-ended chatbot. The underlying session still asks the speaker to identify back-references and antecedents. It cannot independently understand arbitrary English, answer general questions, or freely generate replies.

## One sequence for the entire interaction

The stream is a flat array of `Token` values. User utterances, assistant questions, clarification answers, corrections, and resolved readings are represented in that same sequence.

The earlier learning experiments remain as controlled baselines. Their teaching interfaces accept scene observations; `ConversationSession` and `RelationalDialogueSession` receive ordinary utterances and follow-up answers only.

## Conversational reference memory (0.7)

`ConversationSession` isolates one foundational ability: retaining what an expression referred to across turns.

A demonstration starts with:

```text
Mira and Leo arrived with a bicycle.
She parked it outside.
```

When the second utterance arrives, the session asks whether any expression refers to an earlier mention. The speaker identifies the expression and its referent through ordinary clarification answers. The session can then carry the confirmed links into later turns and ask whether its resolved reading is correct.

A correction can revise a mapping for future turns. Previously completed turns remain immutable snapshots.

## Relational fact acquisition and retrieval (0.8)

`RelationalDialogueSession` adds a generic directed relation store. To teach a fact, the speaker supplies an ordinary utterance and explicitly selects the subject expression, relation expression, and object expression. The learner asks for confirmation before storing the triple. The stored representation is lexical and generic: `(subject, relation, object)`.

For a later turn, the speaker selects the subject and relation expressions from that new utterance. The learner looks up matching objects in the graph. It returns a value only when exactly one distinct object is known, reports all values when the fact is ambiguous, and says it has no stored fact when there is no match.

This tests reuse of learned symbolic relations, not English question comprehension. The speaker still grounds every role explicitly; the learner does not infer subject, predicate, object, question intent, tense, morphology, synonymy, or paraphrase.

## Important limits

- The speaker explicitly identifies every back-reference and its earlier referent. The system does not autonomously detect pronouns or infer coreference from grammar.
- References are exact lexical sequences, matched case-insensitively with edge punctuation ignored. Inflection, synonymy, paraphrase, and context-dependent meanings are not inferred.
- A mapping applies globally within this small conversation. There is no discourse salience model, entity typing, or automatic resolution of competing antecedents.
- The system only substitutes confirmed references in the raw token sequence. It does not interpret predicates, infer event meaning, answer arbitrary factual questions, or generate open-ended replies.
- The questions and confirmation text are templated. This is a reference-memory experiment, not general dialogue understanding.

The purpose of the shell is to make the experiment directly inspectable and usable without disguising these limitations as conversational intelligence.
