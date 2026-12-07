# Deriving game acceptance-criterion candidates

`SemanticGameAcceptanceCriteriaFactory` derives candidate behavioral criteria from a resolved `SemanticGameProfile`. It recognizes only domain facts that explicitly declare a game rule as a movement, collision, or scoring rule, or declare a typed winning condition.

Each candidate retains the source concept ID and relation that caused it to be created. Its criterion ID is deterministic for that category and source concept. Labels come from the profile's lexemes, with a readable identifier fallback.

This is deliberately a candidate-generation step, not verification:

- It does not inspect generated source, infer behavior from assignments/functions, or interpret free-form request prose.
- It does not create evidence mappings or associate test suites with criteria.
- Every candidate begins unverified. A tool observation can satisfy it only after a separate, explicit evidence mapping names the exact criterion, tool, attribute, and typed outcome values.
- Unsupported or undeclared domain behavior produces no criterion. The absence of a candidate is not proof that the behavior is unnecessary.

The factory is generic over the game profile's declared semantic types; it contains no game-name or programming-language branches. Extending its coverage requires adding explicit, reusable domain type relationships and tests.


## Session integration

When a semantic game request is successfully generated, the runtime session now retains the candidates derived from that exact resolved profile as its active acceptance criteria. The criteria are exposed through the existing session-status evaluation API and begin as unverified because no evidence mappings are inferred. A later explicit `SetAcceptanceCriteriaAsync` request can replace them with caller-supplied criteria and exact tool/attribute/value mappings.

A successful generation request with no declared behavioral criteria clears the prior game criteria rather than carrying stale criteria into the new task. Non-game requests do not alter the active acceptance-criteria configuration.
