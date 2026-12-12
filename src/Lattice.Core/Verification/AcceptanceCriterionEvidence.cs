namespace Lattice.Core.Verification;

/// <summary>
/// A criterion assessment tied to one concrete tool observation and its freshness window.
/// Optional verifier metadata identifies the manifest-local declaration and its compatible result category;
/// null verifier metadata denotes the explicit observation-mapping path.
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
