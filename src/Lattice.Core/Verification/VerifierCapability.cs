using System.Collections.Immutable;

namespace Lattice.Core.Verification;

public enum VerificationResultKind
{
    Syntax,
    Dependency,
    Process,
    TestSuite,
    ApplicationBehavior
}

public enum VerificationResultOutcome
{
    Satisfied,
    Failed,
    Partial,
    Inconclusive
}

/// <summary>
/// A manifest declaration limiting one tool's verification claims to a result type and criterion kinds.
/// The two property names identify exact JSON fields in the tool result.
/// </summary>
public sealed record VerifierCapability(
    string Id,
    VerificationResultKind ResultKind,
    ImmutableArray<AcceptanceCriterionKind> CriterionKinds,
    string CriterionIdProperty,
    string OutcomeProperty,
    int FreshnessSeconds = 300);
