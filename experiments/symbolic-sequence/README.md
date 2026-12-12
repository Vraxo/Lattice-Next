# Symbolic sequence experiment 0.6

An isolated symbolic sequence learner. The interaction lives in one append-only token stream. This version retains multiple constructions, composes independently learned changes, and introduces a fragment learner that discards fixed sentence shape and token positions.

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
python demo_fragments.py
```

No third-party packages are required. The experiment is independent of `Lattice.Core`.

## One sequence for the entire interaction

The stream is a flat array of `Token` values. User utterances, world observations, assistant questions, yes/no corrections, tool calls, and tool results are represented in that same sequence.

The pointing-based and unpointed modes both append user utterances, world state, assistant questions, and corrections to the same `TokenStream`. The unpointed modes have no `<pointing>` turns and their public teaching APIs accept no referent map.

## Pointing-based active learning (0.2)

The original active learner is retained as a comparison. It receives ordinary utterances, before/after scenes, and a mapping from token positions to entity IDs. It compares two examples, proposes stable ungrounded words as candidates for the change word, and uses yes/no answers to acquire a reusable construction.

This is useful as a controlled baseline, but the explicit referent map supplies information the learner should ideally acquire itself.

## Unpointed active learning (0.3)

The `UnpointedSequenceDialogue` takes only an ordinary utterance and a scene before and after the described event. No token-to-entity positions, event names, predicate labels, grammatical categories, parsed sentence, or semantic role labels are supplied.

The learner compares two examples and derives which token positions vary, which entities changed in the observed scenes, which properties changed, and which stable words could describe that change. It then asks the speaker to ground the participant position in both examples, followed by the change word. It stays uncertain when candidates are rejected.

## Multiple constructions and clarification (0.4)

`UnpointedMultiSession` retains every successfully learned construction instead of stopping after the first one. A new utterance is checked against all retained constructions. When multiple constructions match, it asks a clarification question rather than silently choosing the first one.

## Composition (0.5)

`interpret_composition` scans every contiguous token window for every learned construction. It matches property signatures against multiple observed entity changes, assigning each change to a distinct, non-overlapping phrase span. It does not split on conjunctions or use a hand-written clause parser.

The demo separately learns `daxes` for a position change and `wugs` for a color change, then combines them in one held-out utterance.

## Fragment transfer (0.6)

`UnpointedFragmentSession` tests a different representation. It deliberately does **not** retain a full sentence pattern, participant slot, token index, or expected phrase length.

During acquisition, it compares two utterances with the same observed property-change signature:

1. Words shared by both utterances become candidate lexical fragments. The speaker confirms which one describes the change.
2. Words that vary between the examples become candidate entity mentions. The speaker confirms which word refers to the changed entity in each example.
3. The learned fragment retains only the confirmed change word and the observed property signature.

The demo learns from:

- `Mira daxes the box` — the changing entity is referred to before the change word.
- `Before dawn, the crate daxes Theo twice` — the changing entity is referred to after the change word, with different surrounding words.

It then tests:

```text
At sunrise, lamp daxes Lina beside the cabin
```

The learned word `daxes` is found at a new position in a longer utterance. The scene shows one entity's position changing, and the learner asks which word in the new sentence refers to that entity. It can therefore handle a changed participant order and arbitrary extra context without adding another sentence template.

This is not autonomous reference resolution: the speaker still answers grounding questions in the new sentence. The important result is narrower—the change fragment transfers without retaining or matching the training sentence's surface layout.

## Important limits

- Every learner is grounded by externally supplied before/after scenes. The scene change is an oracle for which entity and property changed; this is not ordinary text-only conversation.
- The fragment learner requires one changed entity per example and the same changed-property signature across its two acquisition examples.
- It learns an exact surface word, not a lemma. Inflection, synonymy, paraphrase, and morphology are not inferred.
- The fragment learner uses exact token overlap to propose shared words and token variation to propose entity mentions. The human chooses among these candidates; it does not understand arbitrary word classes.
- During interpretation, every alphabetic token other than the learned change word is a grounding candidate. Added context can therefore produce extra questions. If zero or multiple words are confirmed, it remains unresolved.
- A matching property signature helps identify a learned fragment but does not prove that the sentence actually describes the observed event. The speaker supplies participant grounding.
- Question wording is templated. This is not arbitrary natural-language generation, open-ended dialogue, or general English comprehension.
- Composition relies on property signatures and one-to-one assignments. Its assignment search can grow combinatorially.

The sequence engine, pointing-based learner, and earlier unpointed learners remain as controlled baselines. Tool calls are still represented as generated `<tool_call>... </tool_call>` sequence content and dispatched only when complete and inside an assistant turn. The language learners do not yet autonomously decide when to invoke a tool.

## Complexity boundary

Appending one token is amortized (O(1)). Fragment acquisition scans the two utterances to find shared and varying words. Interpretation scans the utterance for the learned anchor and candidate references. This avoids fixed-position matching, but it does not establish that unrestricted symbolic language understanding scales.

## Next falsifiable step

Move away from the scene-change oracle. Test whether a small amount of grounded conversational context can support a multi-turn exchange—retaining who or what a word referred to, asking a useful clarification, and correcting a mistaken interpretation—without an externally supplied before/after scene.

Do not turn this into a hand-written English parser, finite intent list, catalogue of question handlers, or corpus-backed answer system. Keep measuring what is inferred, what transfers to held-out examples, and when the system admits uncertainty.
