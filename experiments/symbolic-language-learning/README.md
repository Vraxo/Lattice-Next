# Interactive symbolic language acquisition experiment 0.2

This is an isolated research prototype, not production Lattice code. It tests a narrower and more honest question than the first prototype: can a symbolic learner acquire a tiny form-to-world-change construction from interaction without being handed semantic role labels or event names?

## Run

```sh
python -m unittest -v
```

No third-party packages are required.

## Versions in this directory

- `learner.py` is the 0.1 baseline. It receives complete semantic role labels and remains as a controlled comparison.
- `interaction.py` is the 0.2 experiment below. It does not receive semantic role labels or event names; it uses world-state changes and human pointing signals.

## Interaction protocol

Each teaching turn contains:

1. A scene before an event and a scene after it. Each entity has an identity and observable properties.
2. A human utterance describing the event.
3. Pointing signals from the human that associate the entity words with entities in the scene.
4. One additional clarification: the human points to the word that describes the observed change.

The learner is **not** given a predicate label, grammatical categories, `agent`/`patient` roles, or a parsed sentence. It computes which entity changed and which of that entity's observable properties changed. It compares two turns, then induces a construction from the stable surface form and the positions of the pointed-to entity words.

Example teaching turns:

```text
Mira daxes the box.
Before: Mira.x=0, box.x=0
After:  Mira.x=0, box.x=1
Pointed entities: Mira -> entity(mira), box -> entity(box)
Pointed change word: daxes

Theo daxes the crate.
Before: Theo.x=0, crate.x=0
After:  Theo.x=0, crate.x=1
Pointed entities: Theo -> entity(theo), crate -> entity(crate)
Pointed change word: daxes
```

The learner can induce a construction equivalent to:

```text
<entity-at-token-0> daxes the <entity-at-token-3> .
```

It also discovers from the state deltas that the second grounded participant is the one whose `x` property changes. Those are learned positions and observed property changes, not supplied semantic role names.

## Held-out checks

The tests ask the learner to:

- interpret a new combination of previously grounded entities;
- check its interpretation against a fresh before/after scene;
- reject a scene where the other participant changes;
- reject scenes with multiple unexplained changes or a different changed property;
- add new entity words through pointing without changing the construction;
- refuse to generalize when the observed changed participant occupies a different utterance position.

## What this does and does not establish

This is a small interactive grounding mechanism, not a conversational language model. The human still supplies referential pointing and points to the change word. The world provides observable state, not semantic annotations. The learner does not yet infer word boundaries, identify the change word by itself, resolve ambiguous references, learn inflection or agreement, ask its own clarifying questions, or sustain multi-turn dialogue. It does not claim general English understanding.

The next falsifiable step is to remove the explicit "point to the change word" signal and have the learner propose candidate words, ask the speaker contrastive questions, and update or reject its hypotheses from yes/no corrections. That would test active language learning rather than passive alignment.

## Design boundary

- No hand-written English grammar, parser, intent list, or sentence templates.
- No neural model, embeddings, or next-token prediction.
- No semantic role labels or pre-labelled event names are supplied to the learner.
- Exact utterances are not retained as canned responses; only the induced construction and grounded lexical links remain.
- Isolated from `Lattice.Core`; do not present this as a production capability.
