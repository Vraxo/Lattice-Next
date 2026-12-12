# Symbolic language acquisition experiment 0.1

This is an isolated research prototype, not production Lattice code. It tests one mechanism: whether a learner can induce a reusable symbolic form–meaning construction from grounded interactions and use it in both comprehension and production.

## Run

```sh
python -m unittest -v
```

No third-party packages are required.

## Learning task

The learner receives two utterance/meaning pairs. The meaning is supplied by an independent toy-world grounding signal; the learner is not given grammatical labels or a sentence parser.

1. `Mira pushes the box.` → `push(agent=person:mira, patient=object:box)`
2. `Theo pushes the crate.` → `push(agent=person:theo, patient=object:crate)`

The learner compares the two surface forms and their semantic roles. The semantic role labels (`agent`, `patient`) are supplied by the independent meaning signal; they are not inferred by this first prototype. It induces the construction:

```text
<agent> pushes the <patient> .
```

It separately retains lexical links learned from the grounded mentions. It discards the two exact observations after generalization.

## Held-out checks

The tests then ask the learned model to:

- comprehend `Mira pushes the crate.` and `Theo pushes the box.`;
- produce `Theo pushes the box.` from the corresponding meaning;
- reject reversed semantic roles;
- learn new grounded fillers (`Nora`, `ball`) without changing the construction.

This is intentionally a very narrow falsifiable experiment. Passing it proves only that this tiny induction operator can align changing surface spans with supplied semantic roles and reuse the resulting construction. It does **not** establish emergent grammatical categories, natural-language understanding, unsupervised grounding, ambiguity resolution, multi-turn discourse, or open-ended conversation.

## Why the meaning signal is explicit

A learner cannot infer what a speaker intended from sentence form alone in every case. This first experiment isolates syntactico-semantic pattern finding by supplying a meaning graph from a shared scene. The next research problems, if this mechanism generalizes, are (1) inducing slot categories from the distribution of their fillers, and (2) inferring and negotiating meaning from interaction rather than receiving a complete annotation.

## Design boundary

- No hand-written English grammar, parser, intent list, or sentence templates.
- No neural model, embeddings, or next-token prediction.
- Training observations are used to induce a compact rule; exact sentences are not retained as response entries after induction.
- The experiment is isolated from `Lattice.Core` and must not be presented as a production capability.
