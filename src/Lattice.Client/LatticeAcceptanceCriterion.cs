namespace Lattice.Client;

/// <summary>An independently assessable requirement supplied by the caller.</summary>
public sealed record LatticeAcceptanceCriterion(
    string Id,
    string Description,
    bool IsRequired = true,
    string Kind = "behavior");
