# Response candidate arbitration

Lattice does not rank answer text by route name, confidence guesses, or textual similarity. A response candidate must expose the exact semantic question it answers, a typed outcome, and the evidence supporting that outcome.

## Shared question-answer validation

Every specialized question response passes through `LatticeResponseValidator` before it is returned by the runtime. The validator checks the response contract:

- the result is a `QuestionAnswered` result for the exact expected semantic meaning;
- a typed truth result uses a supported truth value and the matching evidence polarities;
- an unknown truth result contains no substantive message or evidence;
- a narrative answer contains a non-empty message and at least one sourced evidence node; and
- every evidence node has a valid polarity, source or sourced premises, and valid source metadata.

The same evidence/provenance validation is used by the truth-question arbitrator, so the two paths cannot silently disagree about what constitutes a sourced proof. A malformed specialized answer is converted to `InformationUnavailable`; the runtime does not return the unvalidated message.

This is a structural and provenance check, not a proof that a source is true or that arbitrary answer prose faithfully describes its evidence. It does not rank narrative answers or infer semantic equivalence from text.

## Candidate contract

The first arbitration implementation handles truth-valued answers to unary membership questions. Each candidate contains:

- a unique responder identity;
- the exact semantic meaning being answered;
- a `QuestionAnswered` result with a typed `LatticeTruthValue`; and
- supporting and opposing evidence with explicit polarity and source provenance.

A positive outcome requires positive supporting evidence. A negative outcome requires negative opposing evidence. Both requires both kinds of evidence. Unknown carries neither. Evidence without a source record or a sourced premise is rejected.

Every candidate must refer to the exact expected semantic meaning. Duplicate responder identities, incompatible result kinds, mismatched meanings, unsupported truth values, and evidence with the wrong polarity invalidate arbitration instead of being silently ignored.

## Combining independent knowledge sources

For an individual membership question, the runtime can consult two independent stores:

1. the shared foundational semantic world model; and
2. the session-local knowledge base, which contains user assertions and imported claims.

Previously, a successful world-model lookup returned immediately. A contradictory session assertion could therefore be hidden by that early result.

The runtime now turns both results into typed candidates and combines their evidence:

| Positive evidence | Negative evidence | Result |
|---|---|---|
| Present | Absent | True |
| Absent | Present | False |
| Present | Present | Both |
| Absent | Absent | Unknown |

An Unknown candidate does not erase supported evidence from another responder. All accepted supporting and opposing evidence remains attached to the final result. User assertions remain session-local; arbitration does not promote them into foundational knowledge.

## Deliberate limits

The arbitrator is still a narrow, real overlap—not a general answer-quality scorer. It does not compare arbitrary prose, rank paraphrases, infer semantic equivalence from strings, or introduce agent debates. The shared validator establishes that a response matches its typed request contract and carries sourced evidence; it does not establish that the answer text is semantically entailed by that evidence.

Text-producing responders can participate in arbitration only after they expose structured claims and defensible provenance that can be compared without guessing. Future arbitration should expand by adding typed candidate contracts for additional overlapping responder families, not by adding route-name scores or heuristic confidence weights.
