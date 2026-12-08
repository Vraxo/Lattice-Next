namespace Lattice.Core.Verification;

/// <summary>
/// One bounded verifier claim. It remains a sourced claim until a separate association step
/// decides whether the declared verifier kind can satisfy the targeted criterion.
/// </summary>
public sealed record AcceptanceCriterionVerificationResult(
    string CriterionId,
    string VerifierId,
    VerificationResultKind ResultKind,
    VerificationResultOutcome Outcome,
    string ToolId,
    string ToolCallId,
    DateTimeOffset ObservedAt,
    DateTimeOffset FreshUntil)
{
    public AcceptanceCriterionKind CriterionKind { get; init; }
        = AcceptanceCriterionKind.Behavior;
}
