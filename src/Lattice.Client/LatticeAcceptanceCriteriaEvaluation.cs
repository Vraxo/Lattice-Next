using System.Collections.Immutable;

namespace Lattice.Client;

/// <summary>The latest evidence-backed assessment of the configured acceptance criteria.</summary>
public sealed record LatticeAcceptanceCriteriaEvaluation(
    string GoalStatus,
    ImmutableArray<LatticeAcceptanceCriterionAssessment> Criteria)
{
    public ImmutableArray<LatticeAcceptanceCriterionVerificationResult> VerificationResults { get; init; }
        = ImmutableArray<LatticeAcceptanceCriterionVerificationResult>.Empty;
}

public sealed record LatticeAcceptanceCriterionAssessment(
    string Id,
    string Description,
    bool IsRequired,
    string Status,
    ImmutableArray<LatticeAcceptanceCriterionEvidence> Evidence,
    string? SourceConceptId = null,
    string? SourceRelation = null,
    string? SourceRequirementPath = null,
    string? SourceRequirementType = null,
    string Kind = "behavior");

public sealed record LatticeAcceptanceCriterionEvidence(
    string ToolId,
    string ToolCallId,
    string Outcome,
    DateTimeOffset ObservedAt,
    DateTimeOffset FreshUntil,
    string? VerifierId = null,
    string? ResultKind = null);
