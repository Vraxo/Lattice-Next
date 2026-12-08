namespace Lattice.Core.Verification;

/// <summary>
/// A criterion derived from an explicit semantic source. The source metadata explains why the criterion
/// exists; it is not evidence that the criterion has been satisfied.
/// </summary>
public sealed record AcceptanceCriterionCandidate(
    AcceptanceCriterion Criterion,
    string? SourceConceptId = null,
    string? SourceRelation = null,
    string? SourceRequirementPath = null,
    string? SourceRequirementType = null);
