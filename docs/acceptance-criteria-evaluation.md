# Acceptance criteria evaluation

Lattice represents a requested application goal as independently assessable acceptance criteria. Each criterion has a stable identifier, a human-readable description, and a required/optional flag.

The Core verification model accepts evidence only when it is explicitly associated with a known criterion and carries:
- the producing tool identifier;
- the originating tool-call identifier;
- the observation timestamp;
- the evidence freshness deadline; and
- a bounded outcome (satisfied, failed, or partial).

The evaluator does not interpret free-form model statements, inspect arbitrary tool output, or decide which observation proves which criterion. Those are separate evidence-selection and provenance responsibilities. It only aggregates already-associated observations conservatively.

Fresh evidence with conflicting outcomes makes a criterion conflicting. Expired evidence is stale; evidence timestamped in the future is not usable. A required criterion without fresh supporting evidence prevents verification. A required failed criterion fails the goal. The goal is verified only when at least one required criterion exists and every required criterion has fresh, non-conflicting satisfied evidence. Optional criteria do not block goal verification.

This is the first Core model slice, not yet an end-to-end application verifier. The runtime still needs to preserve user acceptance criteria, map generic tool observations to them using explicit evidence rules, and expose criterion-level results in its response. No client or agent harness is referenced by this model.
