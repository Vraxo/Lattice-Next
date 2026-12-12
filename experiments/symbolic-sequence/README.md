# Symbolic sequence experiment 0.3

An isolated symbolic sequence learner. The interaction lives in one append-only token stream. This version adds an active language-learning path that removes the human's explicit token-to-entity pointing signals.

This remains a narrow, falsifiable research prototype, **not a general conversational English system**. It uses no neural weights, pretrained models, embeddings, corpus lookup, or production Lattice code.

## Run

From this directory:

```sh
python -m unittest discover -s tests -v
python demo.py
python demo_active.py
python demo_unpointed.py
```

No third-party packages are required. The experiment is independent of `Lattice.Core`.

## One sequence for the entire interaction

The stream is a flat array of `Token` values. User utterances, world observations, assistant questions, yes/no corrections, tool calls, and tool results are represented in that same sequence.

The pointing-based and unpointed modes both append user utterances, world state, assistant questions, and corrections to the same `TokenStream`. The unpointed mode has no `<pointing>` turns and its public teaching API accepts no referent map.

## Pointing-based active learning (0.2)

The original active learner is retained as a comparison. It receives ordinary utterances, before/after scenes, and a mapping from token positions to entity IDs. It compares two examples, proposes stable ungrounded words as candidates for the change word, and uses yes/no answers to acquire a reusable construction.

This is useful as a controlled baseline, but the explicit referent map supplies information the learner should ideally acquire itself.

## Unpointed active learning (0.3)

The new `UnpointedSequenceDialogue` takes only:

1. An ordinary utterance.
2. A scene before the described event.
3. A scene after the described event.

No token-to-entity positions, event names, predicate labels, grammatical categories, parsed sentence, or semantic role labels are supplied.

The learner compares two examples and derives:

- which token positions vary between the utterances;
- whether the number of varying word positions matches the number of entities in the scene;
- which entity changed in each before/after pair;
- which observable property changed;
- which stable, unvaried alphabetic words could describe that change.

It then asks the speaker to ground the participant position in **both examples**. For example:

```text
Mira daxes the box.    box.position: 0 -> 1
Theo daxes the crate.  crate.position: 0 -> 1
```

The dialogue proceeds as follows:

```text
Learner: In the first example, does "mira" name the entity whose properties changed?
Teacher: no
Learner: In the first example, does "box" name the entity whose properties changed?
Teacher: yes
Learner: In the second example, does "crate" name the entity whose properties changed?
Teacher: yes
Learner: Does "daxes" describe the change shared by the two scenes?
Teacher: yes
```

Only after both examples confirm the same changing participant position does the learner ask about a stable change-word candidate. A negative answer advances to the next candidate. If the learner cannot establish a consistent participant and change word, it remains uncertain and requests another contrast.

The learned construction records the changing participant's token position and the observed property change. A held-out sentence can then be checked against the learned surface pattern and a fresh scene transition, still without token pointing.

## Important limits of the unpointed experiment

This is a meaningful reduction in supplied supervision, but not unrestricted reference resolution.

- The human still answers explicit yes/no questions. Those answers provide the referential grounding signal, just in conversational form rather than a token-to-entity map.
- This first experiment requires exactly one changing entity in each teaching scene and the same changed-property signature across examples.
- It also requires the number of scene entities to equal the number of varying word positions. This makes elimination possible, but excludes scenes with unmentioned objects or more complex clauses.
- Candidate participant words are the differing alphabetic tokens, tried from left to right. Stable alphabetic words are then tried as change-word candidates. Articles or modifiers may therefore be proposed before the useful word.
- It learns one surface construction. It does not yet infer multiple constructions, pronouns, inflection, agreement, or unrestricted conversational language.
- Held-out interpretation assigns the changed entity to the learned participant slot from the construction and scene delta; it does not independently prove every new noun's denotation.

The question wording is templated. This is not arbitrary natural-language generation.

## Original sequence kernel

The earlier `SequenceEngine` and its `+`, `-`, and `?` fact notation remain as a controlled test of the uniform stream, indexed symbolic state, incremental next-token continuation, corrections, and unknown-fact refusal. That notation is not the language interface.

Tool calls remain represented as generated `<tool_call>... </tool_call>` sequence content and are dispatched only when complete and inside an assistant turn. Neither active language learner currently decides autonomously when to invoke a tool.

## Complexity boundary

Appending one token is amortized (O(1)). A scene comparison is linear in the number of entities and their properties. The active learner scans the current utterances to compare token positions. These small operations do not prove that unrestricted symbolic reasoning or general language understanding scales linearly. The full sequence is retained in memory.

## Next falsifiable step

Next, broaden from one learned construction to competing constructions and ambiguous scenes, requiring the learner to ask clarifying questions when the available evidence is insufficient. Then test whether it can combine independently learned constructions in a held-out multi-turn exchange.

Do not turn this into a hand-written English parser, a finite intent list, a catalogue of question handlers, or a corpus-backed answer system. Keep measuring what is inferred, what is retained, what transfers to held-out examples, and when the system admits uncertainty.
