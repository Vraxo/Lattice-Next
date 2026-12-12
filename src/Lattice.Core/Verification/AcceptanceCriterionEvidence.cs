namespace Lattice.Core.Verification;

/// <summary>
/// A criterion assessment tied to one concrete tool observation and its freshness window.
/// This is a reference to observed evidence, not a trusted fact or model-generated assertion.
/// </summary>
public sealed record AcceptanceCriterionEvidence(
    string CriterionId,
    string ToolId,
    string ToolCallId,
    AcceptanceCriterionEvidenceOutcome Outcome,
    DateTimeOffset ObservedAt,
    DateTimeOffset FreshUntil,
    string? VerifierId = null,
    VerificationResultKind? ResultKind = null);

public enum AcceptanceCriterionEvidenceOutcome
{
    Satisfied,
    Failed,
    Partial
}
