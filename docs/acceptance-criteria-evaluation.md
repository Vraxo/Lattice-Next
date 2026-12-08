# Acceptance criteria evaluation

Lattice assesses a requested goal as a set of independently verifiable criteria. A criterion has a stable ID, a human-readable description, and a required/optional flag. The aggregate goal is verified only when every required criterion has fresh, non-conflicting satisfied evidence.

## Criterion sources

Criteria can currently enter a session through two paths:

1. **Explicit caller configuration.** A client may supply criteria and exact evidence mappings through `ILatticeSession.SetAcceptanceCriteriaAsync`.
2. **Typed semantic game knowledge.** After a successful semantic game-generation request, Lattice derives candidates from explicitly typed game facts: movement, collision, scoring, and winning-condition relations. The source concept ID and source relation are exposed on each criterion assessment.

Derived semantic candidates become the session's active criteria, but they do not create evidence mappings. A successful generation therefore leaves those criteria unverified. When a caller configures a replacement criterion set, the session clears the semantic source metadata from the previous generated set.

Generic program-requirement criteria are the next planned extension. They are not yet automatically derived for ordinary non-game generation requests.

## Evidence and explicit mapping

The Core `AcceptanceCriterionEvidenceMapper` accepts only evidence associated with an existing criterion through an explicit mapping. Each mapping names:
- the exact criterion ID;
- the exact producing tool ID;
- the exact observation attribute;
- a typed value meaning satisfied;
- a distinct typed value meaning failed; and
- optionally, a distinct typed value meaning partial.

Accepted evidence retains the tool ID, originating tool-call ID, observation timestamp, freshness deadline, and bounded outcome. The mapper compares typed values exactly. It does not interpret criterion descriptions, free-form model statements, generated source, or arbitrary log text.

Unknown values, unrelated tools or attributes, stale/future observations, missing call IDs, and unsupported values do not produce criterion evidence. A failed mapping request is rejected without replacing the active criterion configuration.

## Evaluation rules

For each criterion, Lattice considers only evidence observed at or before the assessment time and still within its freshness window.

- Conflicting fresh outcomes produce a conflicting criterion.
- Fresh satisfied, failed, or partial outcomes produce satisfied, failed, or partially satisfied statuses.
- Evidence that has expired is stale.
- No usable evidence leaves the criterion unverified.

For the aggregate goal:
- No required criteria means not assessed.
- Any required failed criterion makes the goal failed.
- Every required criterion must be satisfied for the goal to be verified.
- A mixture of satisfied and incomplete/partial required criteria is partially verified.
- Otherwise the goal remains unverified.

Optional criteria do not block verification. A passing test summary satisfies only a criterion explicitly mapped to that test-result observation; unrelated application behavior remains unverified.

## Runtime session integration

The session API exposes the aggregate goal status and each criterion's status, required flag, description, evidence provenance, and—when derived from semantic game facts—source concept and source relation.

Only observations recorded after the criteria were configured are considered. Replacing the active criteria starts a new evidence window. Semantic game criteria are automatically retained after successful generation and likewise begin an evidence window without any assumed proof.

The runtime does not currently infer generic criteria for every generated program, nor does it automatically decide which test or verifier proves each criterion. Callers must still supply exact mappings. Those are the next roadmap stages; see `.agents/todo.md`.

## Test-run evidence

The shared client-side test-result assessor accepts complete .NET VSTest/Microsoft Testing Platform summaries and Python `unittest` text summaries. It validates summary uniqueness, count consistency, process completion, and output bounds. Failures/errors fail the test-run assessment; skipped or expected-failure cases make it partial. A success summary from a failed process is inconclusive.

Test-run assessment remains distinct from application-goal assessment. A test suite result is only evidence about that test run, not automatic proof that all requested application behaviors are correct.
