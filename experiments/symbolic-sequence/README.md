# Symbolic sequence experiment 0.4

An isolated symbolic sequence learner. The interaction lives in one append-only token stream. This version retains multiple learned constructions and asks clarifying questions when more than one construction fits an utterance and observed change.

This remains a narrow, falsifiable research prototype, **not a general conversational English system**. It uses no neural weights, pretrained models, embeddings, corpus lookup, or production Lattice code.

## Run

From this directory:

```sh
python -m unittest discover -s tests -v
python demo.py
python demo_active.py
python demo_unpointed.py
python demo_multi.py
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

When multiple constructions match, it does not silently choose the first one. It asks a clarification question about the changing participant, using the candidate word in the current sentence:

```text
Learner: Does the changing participant correspond to "Lina"?
Teacher: no
Learner: Does the changing participant correspond to "chest"?
Teacher: yes
Learner: The change described by "daxes" involves participant position 3.
```

The example intentionally learns two competing constructions from the same surface pattern:

- one where the first participant is the changing participant;
- another where the second participant is the changing participant.

Both are retained. The held-out sentence alone does not distinguish them, so the learner asks instead of guessing. If every candidate is rejected, the session leaves the interpretation unresolved.

All teaching turns, observed scenes, learner questions, corrections, and resolutions remain in one token stream. No separate conversation transcript is maintained.

## Important limits

This is a small test of construction retention and clarification, not broad conversational understanding.

- The human still provides yes/no grounding feedback. This replaces explicit pointer maps; it does not eliminate supervision.
- Training examples require one changing entity per scene, matching changed-property signatures, and exactly as many scene entities as varying word positions.
- Candidate participant words are still derived from differing token positions; change words from stable alphabetic positions.
- The clarification mode distinguishes competing learned participant slots when the same surface pattern matches more than one construction. It does not resolve arbitrary semantic ambiguity, pronouns, inflection, agreement, or multiple clauses.
- A held-out interpretation uses the unique changed entity in the observed scene and the speaker's clarification to select a learned participant slot. It does not independently prove every new noun's denotation.
- Question wording is templated. This is not arbitrary natural-language generation.

The sequence engine, pointing-based learner, and first unpointed learner remain available as controlled baselines. Tool calls remain represented as generated `<tool_call>... </tool_call>` sequence content and are dispatched only when complete and inside an assistant turn. The language learners do not yet autonomously decide when to invoke a tool.

## Complexity boundary

Appending one token is amortized (O(1)). A scene comparison is linear in the number of entities and their properties. Interpreting a new observation scans the retained construction list and the utterance tokens. This is not proof that unrestricted symbolic reasoning or general language understanding scales linearly. The full sequence and current construction bank are retained in memory.

## Next falsifiable step

Test whether independently learned constructions can be composed to understand a sentence that combines more than one learned relation, and whether the system can request clarification when evidence is incomplete rather than relying on a fixed two-candidate pattern.

Do not turn this into a hand-written English parser, a finite intent list, a catalogue of question handlers, or a corpus-backed answer system. Keep measuring what is inferred, what is retained, what transfers to held-out examples, and when the system admits uncertainty.
