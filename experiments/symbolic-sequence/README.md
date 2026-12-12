# Symbolic sequence experiment 0.2

An isolated symbolic sequence learner. The interaction lives in one append-only token stream; a small active-learning loop now discovers a word-to-observed-change construction through a real sequence of teaching turns, yes/no corrections, and a held-out test.

This is still a narrow research prototype, **not a general conversational English system**. It does not use neural weights, pretrained models, embeddings, a corpus, or production Lattice code.

## Run

From this directory:

```sh
python -m unittest discover -s tests -v
python demo.py
python demo_active.py
```

No third-party packages are required. The experiment is independent of `Lattice.Core`.

## One sequence for the entire interaction

The stream is a flat array of `Token` values. User utterances, world observations, pointing signals, assistant questions, yes/no corrections, tool calls, and tool results are represented in that same sequence.

A teaching exchange appears in the stream as ordinary turns:

```text
<user> Mira daxes the box </turn>
<world> <before>... </before> <after>... </after> </turn>
<pointing> <referents> 0:mira 3:box </referents> </turn>
<assistant> I have one example... </turn>
...
<assistant> Does the word "daxes" describe the change between the two scenes? </turn>
<user> yes </turn>
<assistant> I learned that "daxes" describes... </turn>
```

No separate conversation-turn objects are used as the dialogue history. World state and pointing are appended as observation turns in the same stream. The learner also maintains a compact symbolic hypothesis so it does not need to rescan the transcript to recover the current learning state.

## Active language acquisition

Each teaching example contains:

1. An ordinary utterance, tokenized on whitespace.
2. A scene before the described event.
3. A scene after the described event.
4. Pointing signals connecting entity words to entities in those scenes.

The learner receives no event name, predicate label, grammatical category, parsed sentence, or semantic role label.

After the first example, it asks for a contrastive example using different entity words. It compares the two examples and derives:

- which entity changed in each scene;
- which observable property changed;
- which grounded token position refers to that entity;
- which token positions vary because they refer to different entities;
- which ungrounded alphabetic tokens are stable across the utterances.

The learner then proposes those stable, ungrounded words as candidate hypotheses, in sequence order. For each candidate, it asks the speaker whether that word describes the observed change. A "no" rejects that candidate and advances to the next one. A "yes" confirms the candidate and stores a reusable surface construction linked to the changed participant position and observed property change.

Example:

```text
Mira daxes the box.    box.position: 0 -> 1
Theo daxes the crate.  crate.position: 0 -> 1
```

The learner is not told that `daxes` is a verb or that the object is a patient. It discovers that the candidate word `daxes` consistently describes the observed change, and that the entity grounded at token position 3 is the changing participant.

It can then test a held-out combination:

```text
Lina daxes the chest.  chest.position: 0 -> 1
```

The interpretation is accepted only when the surface construction, pointed entities, changed participant, and changed property all agree with the new observation.

## What is and is not learned

The learner acquires a small reusable mapping from a word in a surface sequence to an observed relation in the world. The word is not selected by a hardcoded English verb list. A candidate can be wrong; the learner asks and accepts a correction instead of silently committing.

The candidate search is intentionally primitive: it considers stable alphabetic tokens that were not grounded to entities, from left to right. This can cause it to ask about an article or modifier before the useful word. The speaker's negative answer is part of the learning process, not a test failure.

The human still provides entity pointing and observable before/after scenes. This experiment does not yet learn word boundaries, infer references without pointing, learn multiple constructions, handle inflection or agreement, understand pronouns, or sustain unrestricted conversation. Its question wording is a small generated template, not open-ended natural-language generation.

## Original sequence kernel

The earlier `SequenceEngine` and its `+`, `-`, and `?` fact notation remain as a controlled kernel test. They verify append-only turns, indexed symbolic state, incremental next-token continuation, corrections, and unknown-fact refusal. That notation is not the language interface.

Tool calls remain represented as generated `<tool_call>... </tool_call>` sequence content and are dispatched only when complete and inside an assistant turn. The active language learner does not yet decide autonomously when to invoke a tool.

## Complexity boundary

Appending one token is amortized (O(1)). A scene comparison is linear in the number of entities and their properties. The active learner scans the current utterances to compare their token positions. These small operations do not prove that unrestricted symbolic reasoning or general language understanding scales linearly. The full sequence is retained in memory.

## Next falsifiable step

The next step should remove explicit entity pointing and test whether the learner can resolve references from interaction and scene evidence. Then broaden from one learned construction to competing constructions and ambiguous examples, requiring the learner to ask a clarifying question when evidence is insufficient.

Do not turn this into a hand-written English parser, a finite intent list, a catalogue of question handlers, or a corpus-backed answer system. Keep measuring what is inferred, what is retained, what transfers to held-out examples, and when the system admits uncertainty.
