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

## Generic program-requirement criteria

After a successful ordinary scalar generation request, the existing planner can return the validated `SemanticProgram` alongside the rendered result. The ordinary generation responder passes that exact tree to `ProgramRequirementAcceptanceCriteriaFactory`; no source-code parsing, output-text inspection, language-specific logic, or host-specific behavior is involved.

The factory currently derives criteria only from these explicit requirement/expression types:

- `SortRequirement` and nested `SemanticSortExpression` nodes, preserving ascending/descending direction.
- `FilterRequirement` and nested `SemanticFilterExpression` nodes, preserving the declared predicate as the behavioral intent.

Each assessment exposes the source node type and an exact path within the requirement tree. IDs are deterministic hashes of the criterion kind and source path. Other requirement nodes may be traversed to locate supported nested expressions, but are not themselves turned into criteria. Imports, declarations, ordinary control flow, output text, and unsupported nodes do not independently create behavioral criteria.

A successful ordinary generation request replaces the session's active generated criteria. When no supported behavioral criteria can be derived, the prior generated assessment is cleared rather than left attached to the new program. As with semantic game criteria, generic requirement-derived criteria start without evidence mappings or supporting evidence, so generation alone leaves them unverified.

## Declared verifier coverage contracts

A tool manifest may declare verificationCapabilities. Each declaration is scoped to the tool that owns that manifest and contains:
- a manifest-local verifier ID;
- a result category (syntax, dependency, process, test-suite, or application-behavior);
- the criterion kinds that verifier is permitted to report against;
- the exact JSON property containing the criterion ID;
- the exact JSON property containing the outcome; and
- a freshness duration from one second to seven days.

Criterion kinds are explicit structured metadata, not inferred from descriptions. A tool's declared `criterionKinds` can narrow the built-in compatibility matrix, but cannot broaden it:

| Verifier result kind | Compatible criterion kinds |
|---|---|
| `syntax` | `syntax` |
| `dependency` | `dependency` |
| `process` | `process` |
| `test-suite` | `test-suite` |
| `application-behavior` | `behavior`, `sorting`, `filtering`, `movement`, `collision`, `scoring`, `winning-condition`, `application-behavior` |

Both the manifest loader and the result parser reject a declared pair outside this matrix. A claim is associated only through an exact, ordinal criterion ID that exists in the active set and whose kind is allowed by both the global matrix and that tool's capability declaration. Descriptions, source paths, category names, and fuzzy text similarity are never used to choose a criterion. Unknown, unsupported, or ambiguous claims are rejected; the affected criterion remains unverified because no evidence is added.

The result parser accepts only bounded JSON objects with unique property names and string values for the declared criterion ID/outcome fields. Outcomes are exactly satisfied, failed, partial, or inconclusive. A claim retains the emitting tool ID, originating tool-call ID, manifest-local verifier ID, result category, criterion kind, receipt timestamp, and freshness deadline. The server rejects unknown criteria, incompatible result/criterion pairs, undeclared criterion kinds, unsupported outcomes, missing/mismatched tool-call provenance, invalid/future/expired freshness windows, duplicate claims from the same tool call, and oversized output. Verifier IDs are unique only within a tool manifest; the emitting tool ID and tool-call ID remain part of the evidence identity.

Each distinct tool call is a separate verifier observation, including repeated calls from the same verifier. Duplicate claims for the same criterion within one tool call are rejected. Fresh repeated results with the same outcome retain their separate provenance; contradictory fresh outcomes produce a conflicting criterion. Expired evidence is retained in the claim history but does not override newer fresh evidence. When no fresh evidence remains, the criterion is stale. `partial` becomes partially satisfied, `failed` fails the criterion, and `inconclusive` remains visible as a claim without creating evidence or changing status.

In OpenAI-compatible responses, validated claims remain available in `acceptance_criteria.verificationResults`. Associated evidence also exposes the manifest-local verifier ID and result category alongside the tool ID, tool-call ID, outcome, and timestamps. For criteria derived from semantic facts or program requirements, the assessment continues to expose the criterion's source concept/relation or requirement path, preserving the chain from the criterion source through the verifier declaration to the concrete tool observation.

The explicit caller-mapping API remains available for typed tool observations that do not use verifier claims. Those observations and compatible verifier results are evaluated together; conflicting fresh outcomes are surfaced instead of silently giving one source precedence. Generation itself still creates no evidence.

## Outstanding verification plan

OpenAI-compatible responses enrich `acceptance_criteria` with `outstandingCriteria` and `verificationStopReason`. Each outstanding entry is a required, non-satisfied criterion and includes its current status, an evidence-gap code (`NoEvidence`, `InconclusiveEvidence`, `StaleEvidence`, `PartialEvidence`, `ConflictingEvidence`, or `FailedEvidence`), and only the verifier capabilities currently discovered in the tool registry that both declare the criterion kind and pass the global compatibility matrix. Each option identifies the tool, manifest-local verifier, result kind, declared claim properties, freshness window, and required permissions. Satisfied and optional criteria are not scheduled; failed or conflicting criteria are surfaced without offering another check because the workflow must stop for those states.

`verificationStopReason` is one of `NoRequiredCriteria`, `AllRequiredCriteriaSatisfied`, `RequiredCriterionFailed`, `ConflictingEvidence`, `VerificationRequired`, or `NoCompatibleVerifier`. This is a deterministic planning view, not an invocation: the server does not call any listed tool, request approval, save files, or run a process. The compatible tool schema remains separately available to the model, while permission and execution approval remain with the connected client.

When a tool observation arrives, its verifier claims are added to the session immediately before the runner processes the next observation. The following status read therefore sees the updated evidence and goal assessment in chronological order. The final response projects the current outstanding plan from that updated status and the currently discovered tool descriptors.

## Remaining verification boundary

The verifier-result association path is deterministic and freshness-bounded. The remaining limitation is coverage: a criterion stays unverified when no compatible verifier capability or explicit manual mapping supplies evidence. The later workflow stages in `.agents/todo.md` still coordinate checks, approvals, and bounded repair.

## Test-run evidence

The shared client-side test-result assessor accepts complete .NET VSTest/Microsoft Testing Platform summaries and Python `unittest` text summaries. It validates summary uniqueness, count consistency, process completion, and output bounds. Failures/errors fail the test-run assessment; skipped or expected-failure cases make it partial. A success summary from a failed process is inconclusive.

Test-run assessment remains distinct from application-goal assessment. A test suite result is only evidence about that test run, not automatic proof that all requested application behaviors are correct.
