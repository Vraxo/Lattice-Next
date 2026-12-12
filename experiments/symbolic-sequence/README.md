# Symbolic sequence experiment 0.8

An isolated symbolic sequence learner. The interaction lives in one append-only token stream. This version adds a conversational reference-memory experiment: it can ask what a word refers to, retain the link across turns, check a later interpretation, and accept a correction.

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

Run `python chat.py` to interact with the reference-memory experiment instead of following a fixed demonstration. Enter ordinary utterances; answer its clarification questions with `yes`, `no`, or the exact phrase it requests. Use `:references` to inspect learned mappings, `:stream` to inspect the shared token stream, `:help` for commands, and `:quit` to exit. The shell keeps one conversation session alive until exit.

This makes the existing experiment directly usable, but it does not turn it into an open-ended chatbot. It still asks the speaker to identify possible back-references and their antecedents; it cannot independently understand arbitrary statements, answer general questions, or freely generate replies.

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

When the second utterance arrives, the session asks whether any expression refers to an earlier mention. The speaker identifies the expression and its referent through ordinary clarification answers:

```text
Learner: Does any word or phrase in this sentence refer to something mentioned earlier?
Teacher: yes
Learner: Which word or phrase in the current sentence refers to an earlier mention?
Teacher: She
Learner: Which earlier word or phrase does "She" refer to?
Teacher: Mira
Learner: Should I remember "She" as referring to "Mira"?
Teacher: yes
```

The same process can ground `it` to `a bicycle`. The session then carries both links into a later turn:

```text
She moved it beside the gate.
```

It proposes `Mira moved a bicycle beside the gate.` and asks whether that reading is correct.

A correction is also conversational. When the speaker rejects the reading, the session asks which resolved expression was wrong and what earlier expression it should refer to instead. After confirming `She -> Leo`, subsequent turns use `Leo`.

The learner does not receive a token-to-entity map, scene transition, preselected pronoun list, sentence parse, subject/object labels, or a predefined set of dialogue intents. It only stores an explicit lexical link after the speaker identifies and confirms it.

## Relational fact acquisition and retrieval (0.8)

`RelationalDialogueSession` adds a generic directed relation store. To teach a fact, the speaker supplies an ordinary utterance and explicitly selects the subject expression, relation expression, and object expression from it. The learner asks for confirmation before storing the triple. The stored representation is lexical and generic: `(subject, relation, object)`.

For a later turn, the speaker selects the subject and relation expressions from that new utterance. The learner looks up matching objects in the graph. It returns a value only when exactly one distinct object is known, reports all values when the fact is ambiguous, and says it has no stored fact when there is no match. The demo teaches `Mira — owns → a bicycle` and `Mira — owns → a scooter`, then retrieves both from a differently worded query and refuses to invent an answer for `Leo`.

This tests reuse of learned symbolic relations, not English question comprehension. The speaker still grounds every role explicitly; the learner does not infer subject, predicate, object, question intent, tense, morphology, synonymy, or paraphrase. Relation lookup is exact lexical matching, and the graph stores directed facts without a world model or truth-maintenance system.

## Important limits

- The speaker explicitly identifies every back-reference and its earlier referent. The system does not autonomously detect pronouns or infer coreference from grammar.
- References are exact lexical sequences, matched case-insensitively with edge punctuation ignored. Inflection, synonymy, paraphrase, and context-dependent meanings are not inferred.
- A mapping applies globally within this small conversation. There is no discourse salience model, entity typing, or automatic resolution of competing antecedents.
- The system only substitutes confirmed references in the raw token sequence. It does not interpret predicates, infer event meaning, answer arbitrary factual questions, or generate open-ended replies.
- The correction loop can revise a mapping for future turns. Previously completed turns remain immutable snapshots.
- The questions and confirmation text are templated. This is a reference-memory experiment, not general dialogue understanding.

The key distinction from the previous experiments is that no before/after scene is supplied. The grounding signal is the speaker's explicit selection and confirmation in the conversation itself.

## Complexity boundary

Let (n) be the number of tokens in an utterance and (r) the number of learned reference phrases. Applying references scans the utterance against the stored phrases; this simple version is (O(nr)) in the worst case, plus the cost of emitting replacements. The full history and reference map are retained in memory.

## Next falsifiable step

Next test: reduce the amount of explicit role selection without introducing a hand-written grammar, then measure whether the system can discover relations from contrasting examples rather than having the speaker label each triple.

Do not turn this into a hand-written English parser, finite intent list, catalogue of question handlers, or corpus-backed answer system. Keep measuring what is learned, what transfers to held-out turns, and when the system admits uncertainty.
