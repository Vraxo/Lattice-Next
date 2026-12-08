namespace Lattice.Client;

/// <summary>A verifier claim validated against the emitting tool's declared coverage capability.</summary>
public sealed record LatticeAcceptanceCriterionVerificationResult(
    string CriterionId,
    string VerifierId,
    string ResultKind,
    string Outcome,
    string ToolId,
    string ToolCallId,
    DateTimeOffset ObservedAt,
    DateTimeOffset FreshUntil,
    string CriterionKind);
