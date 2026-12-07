# Acceptance criteria evaluation

Lattice represents a requested application goal as independently assessable acceptance criteria. Each criterion has a stable identifier, a human-readable description, and a required/optional flag.

The Core verification model accepts evidence only when it is explicitly associated with a known criterion and carries:
- the producing tool identifier;
- the originating tool-call identifier;
- the observation timestamp;
- the evidence freshness deadline; and
- a bounded outcome (satisfied, failed, or partial).

The evaluator does not interpret free-form model statements, inspect arbitrary tool output, or decide which observation proves which criterion. Those are separate evidence-selection and provenance responsibilities. The Core `AcceptanceCriterionEvidenceMapper` now provides a deliberately narrow mapping step: each rule names an existing criterion, exact tool ID, exact attribute name, and distinct typed values for satisfied, failed, and optionally partial outcomes. It accepts only fresh `ExternalObservation` values with tool-call provenance, and compares values exactly. Unknown values, unrelated tools/attributes, stale/future observations, and observations without call IDs produce no criterion evidence. This mapping is explicit configuration; it does not infer a rule from criterion prose or from tool output.

Fresh evidence with conflicting outcomes makes a criterion conflicting. Expired evidence is stale; evidence timestamped in the future is not usable. A required criterion without fresh supporting evidence prevents verification. A required failed criterion fails the goal. The goal is verified only when at least one required criterion exists and every required criterion has fresh, non-conflicting satisfied evidence. Optional criteria do not block goal verification.

This is not yet an automatic end-to-end application verifier. The Core model provides explicit evidence mapping and conservative aggregation; the runtime exposes caller-configured criteria and can also derive narrow criteria from manifest-declared typed outcomes. General natural-language criterion extraction and broader application-behavior coverage remain outstanding. No client or agent harness is referenced by the Core model.

## Runtime session integration

A session can be configured with explicit criteria and evidence mappings through
`ILatticeSession.SetAcceptanceCriteriaAsync`. The request replaces the active criteria.
Each mapping names one criterion, one exact tool ID, one exact observation attribute,
and typed scalar values for satisfied, failed, and optionally partial outcomes.

The runtime applies only fresh observations recorded after the configuration call.
Session status exposes the aggregate goal status and each criterion's status, required
flag, description, and supporting tool-call provenance. A passing test summary therefore
satisfies only a criterion explicitly mapped to that test-result observation; unrelated
application behavior remains unverified.

Criteria and mappings are caller-supplied structured input. The runtime does not infer
them from natural-language requests, arbitrary tool output, or log text. Automatic
criterion extraction and task-appropriate mapping selection remain separate work.


## Python unittest evidence

The shared client-side test-result assessor also accepts one complete Python
`unittest` text summary (`Ran N tests in ...` followed by `OK` or
`FAILED`). It validates the reported counts, process completion, output bounds,
and uniqueness of the summary. Failures/errors fail the test criterion; skipped
and expected-failure cases make it partial. An `OK` summary from a failed process
is inconclusive. As with .NET summaries, this evidence applies only to the
reported test run and never verifies the overall application goal by itself.

## Manifest-declared acceptance outcomes

A tool observation binding may declare an optional `acceptance` object containing a
criterion ID, description, and exact typed values for satisfied, failed, and optionally
partial outcomes. The values must match the binding's primitive type. A binding may
also set `required: false`; an absent or null optional result property is skipped
without discarding other observations from the same tool result.

The runtime creates an automatic criterion only when the latest fresh observation for
that tool and criterion contains one of the declared outcome values. Values such as
`not-requested` do not create a criterion. Automatic criterion IDs are namespaced by
tool ID. The latest observation replaces older results for the same declared criterion,
and its evidence retains the originating tool-call ID.

This mechanism is declarative and tool-agnostic: a tool author defines what its own
result can verify. It does not infer that the criterion covers unrelated application
behavior. For example, a generated-program runner can declare that an exact stdout
comparison verifies the stdout criterion, but that result does not verify launch,
rendering, interaction, or other application requirements.
