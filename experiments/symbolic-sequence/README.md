# Symbolic sequence experiment 0.5

An isolated symbolic sequence learner. The interaction lives in one append-only token stream. This version retains multiple learned constructions, clarifies ambiguous matches, and tests whether two independently learned constructions can be composed in one unseen utterance against multiple observed world changes.

This remains a narrow, falsifiable research prototype, **not a general conversational English system**. It uses no neural weights, pretrained models, embeddings, corpus lookup, or production Lattice code.

## Run

From this directory:

```sh
python -m unittest discover -s tests -v
python demo.py
python demo_active.py
python demo_unpointed.py
python demo_multi.py
python demo_composition.py
```

No third-party packages are required. The experiment is independent of `Lattice.Core`.

## One sequence for the entire interaction

The stream is a flat array of `Token` values. User utterances, world observations, assistant questions, yes/no corrections, tool calls, and tool results are represented in that same sequence.

The pointing-based and unpointed modes both append user utterances, world state, assistant questions, and corrections to the same `TokenStream`. The unpointed modes have no `<pointing>` turns and their public teaching APIs accept no referent map.

## Pointing-based active learning (0.2)

The original active learner is retained as a comparison. It receives ordinary utterances, before/after scenes, and a mapping from token positions to entity IDs. It compares two examples, proposes stable ungrounded words as candidates for the change word, and uses yes/no answers to acquire a reusable construction.

This is useful as a controlled baseline, but the explicit referent map supplies information the learner should ideally acquire itself.

## Unpointed active learning (0.3)

The `UnpointedSequenceDialogue` takes only:

1. An ordinary utterance.
2. A scene before the described event.
3. A scene after the described event.

No token-to-entity positions, event names, predicate labels, grammatical categories, parsed sentence, or semantic role labels are supplied.

The learner compares two examples and derives which token positions vary, which entities changed in the observed scenes, which properties changed, and which stable words could describe that change. It then asks the speaker to ground the participant position in both examples, followed by the change word. It stays uncertain when candidates are rejected.

The learned construction can be tested on a held-out sentence and fresh scene transition without token pointing.

## Multiple constructions and clarification (0.4)

`UnpointedMultiSession` builds on the same acquisition process but keeps every successfully learned construction instead of stopping after the first one. After each confirmed construction, it starts a fresh learner while retaining the existing knowledge and conversation stream.

A new utterance is checked against all retained constructions. When exactly one construction matches the surface pattern and observed property change, the session uses it directly.

When multiple constructions match, it does not silently choose the first one. It asks a clarification question about the changing participant, using the candidate word in the current sentence. If every candidate is rejected, the session leaves the interpretation unresolved.

All teaching turns, observed scenes, learner questions, corrections, and resolutions remain in one token stream. No separate conversation transcript is maintained.

## Composition (0.5)

`interpret_composition` tests multiple learned phrase patterns against one utterance and multiple scene changes.

It does not split on `and`, `while`, punctuation, or any other conjunction. Instead, it scans every contiguous token window for every learned construction. A match proposes that a phrase span describes an entity change when the observed changed-property signature agrees with that construction. A valid composition assigns every observed entity change to a distinct, non-overlapping phrase span.

The held-out demonstration separately learns:

- `daxes`: a position change associated with the first participant;
- `wugs`: a color change associated with the second participant.

It then tests one unseen utterance containing both constructions. The before/after scene changes the position of `mira` and the color of `lamp`. The matcher must associate the first learned construction with the first phrase span and the second construction with the second span. The connector word is merely an intervening token.

If more than one complete assignment fits, the session asks the speaker to confirm candidate mappings one by one. Rejecting every candidate leaves the composition unresolved.

## Important limits

This is a small test of construction retention, clarification, and composition, not broad conversational understanding.

- The human still provides yes/no grounding feedback during acquisition and can be asked to resolve ambiguous compositions. This replaces explicit pointer maps; it does not eliminate supervision.
- Training examples require one changing entity per scene, matching changed-property signatures, and exactly as many scene entities as varying word positions.
- Candidate participant words are still derived from differing token positions; change words from stable alphabetic positions.
- The acquired patterns are fixed-length surface patterns with wildcard participant positions. There is no general word segmentation, morphology, syntax, reference resolution, or open-vocabulary semantic model.
- Composition relies on scene property signatures and a one-to-one assignment of changed entities to non-overlapping matched spans. It does not derive arbitrary causal relations or understand conjunction meaning. Enumerating all assignments can grow combinatorially when many spans and changes match.
- A held-out interpretation uses observed changed entity IDs and the learned participant slot. It does not independently prove every new noun's denotation.
- Question wording is templated. This is not arbitrary natural-language generation.

The sequence engine, pointing-based learner, and first unpointed learner remain available as controlled baselines. Tool calls remain represented as generated `<tool_call>... </tool_call>` sequence content and are dispatched only when complete and inside an assistant turn. The language learners do not yet autonomously decide when to invoke a tool.

## Complexity boundary

Appending one token is amortized (O(1)). A scene comparison is linear in the number of entities and their properties. Composition scans each construction across contiguous token windows, then searches for non-overlapping assignments; the assignment search can be combinatorial. This is a deliberately small experiment, not evidence that unrestricted symbolic reasoning or general language understanding scales.

## Next falsifiable step

Test whether learned participant references and construction fragments can transfer when their surface order or surrounding words change, without hand-writing alternate templates. Then test whether the system can request the minimum clarification needed when the evidence underdetermines the interpretation.

Do not turn this into a hand-written English parser, a finite intent list, a catalogue of question handlers, or a corpus-backed answer system. Keep measuring what is inferred, what is retained, what transfers to held-out examples, and when the system admits uncertainty.
