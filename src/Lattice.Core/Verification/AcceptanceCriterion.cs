namespace Lattice.Core.Verification;

/// <summary>A required or optional, independently assessable part of a requested goal.</summary>
public sealed record AcceptanceCriterion(
    string Id,
    string Description,
    bool IsRequired = true,
    AcceptanceCriterionKind Kind = AcceptanceCriterionKind.Behavior);
