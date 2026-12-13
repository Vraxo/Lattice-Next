# Symbolic sequence experiment 0.13

An isolated symbolic research prototype. It contains a small first-order inference kernel and several deliberately narrow language-acquisition experiments.

**This is not a general conversational English system.** It uses no neural weights, pretrained models, embeddings, corpus lookup, or production Lattice code.

## Run

~~~sh
python -m unittest discover -s tests -v
python chat.py
~~~

## Proof-directed symbolic continuation

The new `SymbolicContinuation` kernel expands an explicit symbolic goal one terminal at a time. Rewrite rules use unification and may require premises to be proved by the existing `InferenceEngine`. A token is emitted only when all successful derivations agree; ambiguity, missing proof, and search limits are reported rather than guessed.

This is not statistical training or next-token prediction. The kernel does not count token transitions or rank likely words. It is also not an English parser: the symbolic goal and language constructions must already exist. See [the continuation architecture and limitations](SYMBOLIC_CONTINUATION.md).

## Raw sequence continuation

`RawSequenceContinuation` accepts an ordinary text prefix directly and analyzes its tokens without a symbolic goal, rewrite rules, corpus, or training phase.

~~~python
from symbolic_sequence import RawSequenceContinuation

continuation = RawSequenceContinuation()

print(continuation.continue_text("1 2 3"))
# proposed: 4, under the constant-difference hypothesis

print(continuation.continue_text("red blue red blue"))
# proposed: red, under the repeating-block hypothesis

print(continuation.continue_text("the cat sat on the"))
# underdetermined: no continuation is justified by the implemented patterns
~~~

The first implementation recognizes two general inductive structures: constant-step integer sequences and repeated symbolic blocks. These are explicit pattern hypotheses, not logical entailments: every finite prefix admits alternative futures. A result marked `proposed` therefore exposes the pattern and its explanation. A prefix outside these structures returns `underdetermined` rather than an arbitrary word.

This is a small sequence-pattern capability, not ordinary-language continuation. It does not yet know that "the cat sat on the" could be continued with "mat"; that requires acquired linguistic structure and context, which remain separate work.

## Grounded sentence continuation

`GroundedSequenceContinuation` learns a reusable sentence surface from two ordinary sentences paired with grounded relation facts. The caller supplies complete relation facts, but does not supply token positions or a parse. The learner finds the entity phrases in each utterance, replaces them with subject/object slots, and asks the speaker to confirm that the resulting structures correspond.

~~~python
from symbolic_sequence import GroundedSequenceContinuation

model = GroundedSequenceContinuation()
model.observe("The cat sat on the mat.", "cat", "sits_on", "mat")
question = model.observe("The dog sat on the rug.", "dog", "sits_on", "rug")
model.answer(True)

result = model.continue_text("the cat sat on the")
print(result.status, result.next_symbol)
# proposed mat
~~~

The acquired construction is `the {subject} sat on the {object}`. The next word is supplied by the symbolic fact `sits_on(cat, mat)`, not by token frequency or a stored completion string. Adding `sits_on(bird, branch)` lets the same acquired construction continue `the bird sat on the` as `branch`. Multiple supported objects are reported as ambiguous.

This is a deliberately narrow proof of grounded construction reuse, not general English continuation. The relation facts are supplied as knowledge; the learner does not yet infer arbitrary relations or acquire a broad grammar. It supports the exact acquired surface arrangement and does not silently paraphrase it.

## Current experiments

- **Grounded sentence continuation:** induces a two-entity surface construction from whole grounded sentences and uses symbolic relation facts to continue raw prefixes.
- **Raw sequence continuation:** direct analysis of ordinary token prefixes for repeating blocks and constant-step integer patterns. Returns explicit hypotheses or an underdetermined result.
- **Proof-directed symbolic continuation:** unification-driven expansion with optional logical premises and proof-preserving ambiguity. General kernel only; no built-in English grammar.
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
