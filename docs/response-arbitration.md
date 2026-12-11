# Response candidate arbitration

Lattice does not rank answer text by route name, confidence guesses, or textual similarity. A response candidate must expose the exact semantic question it answers, a typed outcome, and the evidence supporting that outcome.

## Candidate contract

The first implementation arbitrates truth-valued answers to unary membership questions. Each candidate contains:

- a unique responder identity;
- the exact semantic meaning being answered;
- a QuestionAnswered result with a typed LatticeTruthValue; and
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

This is a narrow, real overlap—not a general answer-quality scorer. It does not compare arbitrary prose, rank paraphrases, infer semantic equivalence from strings, or introduce agent debates. Text-producing responders can participate only after they expose structured claims and defensible provenance that can be compared without guessing.

Future arbitration should expand by adding typed candidate contracts for additional overlapping responder families, not by adding route-name scores or heuristic confidence weights.
