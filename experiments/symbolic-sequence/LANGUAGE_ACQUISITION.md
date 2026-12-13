# Natural-language acquisition: architecture contract

## Why this exists

The symbolic-sequence prototype has useful isolated mechanisms, but it is not a natural-language system. Its inference REPL requires predicate notation, its reference learner asks the speaker to identify every back-reference, and its earlier construction learners depend on narrow scene comparisons. None of those components can independently understand or carry on an ordinary English conversation.

This document changes the experiment's acceptance criteria. New work in this directory must move toward ordinary-language understanding and generation, not merely add more symbolic syntax or another domain-specific reasoning engine.

## Non-negotiable constraints

- The user communicates in ordinary language. No predicate notation, protocol markers, special commands, or token-index instructions are required for conversation.
- No pretrained neural model, embeddings, pretrained weights, or corpus lookup at runtime.
- No hand-authored English grammar, finite intent catalog, canned response catalog, or per-task handlers.
- General mechanisms may be programmed. Particular lexical meanings, constructions, and semantic relations must be acquired from evidence or explicitly supplied as knowledge, not silently hard-coded.
- The system must distinguish observations, learned hypotheses, confirmed knowledge, and unresolved ambiguity.
- When evidence is insufficient, it should ask a meaningful clarification rather than invent an interpretation.
- Understanding and generation are both required. A system that only stores input, substitutes pronouns, or emits symbolic structures is not conversational.

## The missing central mechanism

The missing component is a bidirectional language-acquisition process:

1. **Observe** ordinary utterances in context.
2. **Form hypotheses** about reusable symbolic units and how they compose, using general sequence comparison, alignment, abstraction, and memory mechanisms.
3. **Ground** those hypotheses in interaction or observable context. Do not require the teacher to label every word position or provide a hand-written parse.
4. **Compose** a meaning representation from previously acquired units when a new utterance arrives.
5. **Reason** over that representation using general mechanisms, including the inference kernel where appropriate.
6. **Realize** a response as ordinary language using acquired constructions, not fixed response templates.
7. **Correct** hypotheses when the speaker rejects an interpretation, and carry the correction into later, structurally different utterances.

The inference engine is downstream of language understanding. It is not the language interface.

## Unified sequence foundation

The system's internal conversation representation is one flat sequence. Ordinary text tokens, speaker markers, and turn boundaries coexist in that stream. Monologue continuation and assistant-turn continuation must use the same next-token operation; dialogue is not a second generator layered on top of a text model.

The current `SequenceContinuationModel` is only a diagnostic baseline for this interface. It memorizes bounded local transitions from supplied sequences. It demonstrates that plain text and turn-marked conversation can pass through one continuation path, but it does not understand meaning, learn compositional structure, or meet the no-corpus-lookup requirement. It must not be mistaken for the intended symbolic language architecture or used as evidence that Lattice can converse.

Turn markers are internal structure. They are not special syntax that a person must type when speaking to Lattice.

## First falsifiable milestone

Build one end-to-end, deliberately small acquisition experiment around ordinary sentences describing relations between entities. The target is not broad English competence; it is proof that the system can acquire and reuse a compositional mapping rather than memorize whole sentences.

A successful experiment must demonstrate all of the following:

- Accept unmodified English sentences as input.
- Acquire a reusable relation/construction from multiple examples through interaction or grounded evidence, without token-index labels or a supplied grammar.
- Represent the acquired meaning symbolically, with provenance showing which evidence supports it.
- Interpret a held-out sentence containing new entity words and a changed surface arrangement when the evidence supports that interpretation.
- Answer a natural-language question about the represented meaning.
- Generate an ordinary-language answer from the meaning representation.
- Reject or correct a mistaken interpretation and use the correction on a later turn.
- Include negative tests showing that ambiguous or unsupported sentences are not confidently interpreted.

The exact learned fragment and examples must be chosen so the experiment tests compositional generalization, not a prewritten English rule. Tests must include unseen combinations, not just paraphrases of training strings.

## Architectural boundary

Keep this work in experiments/symbolic-sequence/ while it is experimental. Do not wire it into production Lattice or claim general English understanding. Reuse the token stream and inference engine where useful, but do not make either one the public conversational interface.

A milestone is complete only when the end-to-end tests above pass. More predicates, rules, commands, demos, or stored utterances do not count as progress toward this milestone by themselves.
