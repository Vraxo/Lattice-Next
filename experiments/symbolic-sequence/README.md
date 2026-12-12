# Symbolic sequence experiment 0.7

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
```

No third-party packages are required. The experiment is independent of `Lattice.Core`.

## One sequence for the entire interaction

The stream is a flat array of `Token` values. User utterances, assistant questions, clarification answers, corrections, and resolved readings are represented in that same sequence.

The earlier learning experiments remain as controlled baselines. Their teaching interfaces accept scene observations; the new `ConversationSession` does not. It receives ordinary utterances and follow-up answers only.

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

## Important limits

- The speaker explicitly identifies every back-reference and its earlier referent. The system does not autonomously detect pronouns or infer coreference from grammar.
- References are exact lexical sequences, matched case-insensitively with edge punctuation ignored. Inflection, synonymy, paraphrase, and context-dependent meanings are not inferred.
- A mapping applies globally within this small conversation. There is no discourse salience model, entity typing, or automatic resolution of competing antecedents.
- The system only substitutes confirmed references in the raw token sequence. It does not interpret predicates, infer event meaning, answer arbitrary factual questions, or generate open-ended replies.
- The correction loop can revise a mapping for future turns. Previously completed turns remain immutable snapshots.
- The questions and confirmation text are templated. This is a reference-memory experiment, not general dialogue understanding.

The key distinction from the previous experiments is that no before/after scene is supplied. The only grounding signal is the speaker's answer in the conversation itself.

## Complexity boundary

Let (n) be the number of tokens in an utterance and (r) the number of learned reference phrases. Applying references scans the utterance against the stored phrases; this simple version is (O(nr)) in the worst case, plus the cost of emitting replacements. The full history and reference map are retained in memory.

## Next falsifiable step

Test whether the system can acquire a reusable relational fact from conversational corrections and use it to answer a new question, without relying on fixed sentence positions or prewritten question handlers.

Do not turn this into a hand-written English parser, finite intent list, catalogue of question handlers, or corpus-backed answer system. Keep measuring what is learned, what transfers to held-out turns, and when the system admits uncertainty.
