# Symbolic sequence experiment 0.13

An isolated symbolic research prototype. It contains a small first-order inference kernel, narrow language-acquisition experiments, and a shared next-token continuation baseline.

**This is not a general conversational English system.** It uses no neural weights, pretrained models, embeddings, or production Lattice code. The continuation baseline learns only from sequences explicitly supplied to it; it does not understand their meaning or generalize compositionally.

## Run

~~~sh
python -m unittest discover -s tests -v
python continuation_demo.py
python chat.py
~~~

## Unified sequence continuation

`SequenceContinuationModel` provides one next-token operation for both ordinary text and conversational streams. It learns observed token transitions with bounded context and uses the same `continue_from` method in either case.

A conversation is already a single flat `TokenStream`: speaker markers such as `<user>` and `<assistant>`, ordinary text tokens, and `</turn>` boundaries are all part of the same sequence. There is no separate dialogue generator. A caller supplies the prefix ending in `<assistant>`; continuation stops when the model emits `</turn>`. Plain text uses the same method and can stop at `<|end|>`.

The baseline backs off to shorter non-empty contexts when necessary, resolves ties deterministically, and returns no prediction when it has no matching context evidence. Training observations are independent, so it does not invent a transition from the end of one example to the start of another.

This is deliberately only a **continuation baseline**. It is an observed-context transition model, not the intended symbolic language architecture: it memorizes local sequence regularities, does not interpret meaning, cannot reliably answer unseen questions, and does not demonstrate compositional understanding. The demo proves only that one continuation mechanism handles both flat text and turn-marked streams.

## Current experiments

- **Unified sequence continuation:** one context-based next-token operation for text and multi-turn streams, using explicit speaker and turn-boundary tokens from the beginning. Diagnostic baseline only; not language understanding.
- **Symbolic inference:** open-vocabulary predicates, variables, unification, reusable rules, and query evaluation. Its REPL requires explicit symbolic notation; it is not an English interface.
- **Reference memory:** stores speaker-confirmed lexical back-references across turns. It does not infer pronouns or sentence meaning.
- **Grounded phrase acquisition:** compares two ordinary utterances paired with before/after scenes, proposes shared lexical candidates, and asks the speaker to confirm a phrase-to-observed-property association. Scene entity IDs must occur as words in the utterance. It can reuse a confirmed phrase with a new entity name in a held-out utterance.

## Grounded phrase acquisition

The new GroundedPhraseLearner accepts whole utterances and scenes. It does not ask the speaker for token indices or grammatical roles. It compares two examples with the same single-entity property change, finds lexical material shared across the utterances, excludes entity IDs grounded in each scene, and asks whether a candidate phrase expresses the observed change.

A minimal example:

~~~python
from symbolic_sequence import EntityState, GroundedPhraseLearner, Scene

learner = GroundedPhraseLearner()

before = Scene.create(
    EntityState.create("Mira", position="left"),
    EntityState.create("box", color="blue"),
)
after = Scene.create(
    EntityState.create("Mira", position="right"),
    EntityState.create("box", color="blue"),
)
learner.observe("Mira daxes the box", before, after)

# A second example with different entity words, same observed change.
before = Scene.create(
    EntityState.create("Mira", position="left"),
    EntityState.create("lamp", color="red"),
)
after = Scene.create(
    EntityState.create("Mira", position="right"),
    EntityState.create("lamp", color="red"),
)
question = learner.observe("Mira daxes the lamp", before, after)
print(question.text)
learner.answer(True)
~~~

A later utterance such as "Leo daxes the crate" can be checked against a scene in which Leo's position changed. This is a narrow grounded lexical association, not general sentence understanding.

## Explicit limitations

The grounded learner does **not** infer grammar, argument structure, tense, negation, quantification, questions, or arbitrary word meanings. It uses exact entity-name matching and a single changed entity/property signature. Its candidate selection can include function words such as "the"; confirmation is required. Its generated interpretation is a structured result, not a natural-language conversational answer.

The broader goal remains bidirectional natural-language understanding and generation. None of the current experiments meets that goal. More predicates, rules, commands, demos, or stored utterances do not count as progress by themselves.
