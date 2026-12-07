using System.Collections.Immutable;

namespace Lattice.Client;

/// <summary>
/// Replaces the active acceptance criteria and their explicit evidence mappings for a session.
/// </summary>
public sealed record LatticeAcceptanceCriteriaRequest(
    ImmutableArray<LatticeAcceptanceCriterion> Criteria,
    ImmutableArray<LatticeAcceptanceCriterionEvidenceMapping> Mappings);
