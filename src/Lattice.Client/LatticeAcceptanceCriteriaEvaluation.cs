using System.Collections.Immutable;

namespace Lattice.Client;

/// <summary>The latest evidence-backed assessment of the configured acceptance criteria.</summary>
public sealed record LatticeAcceptanceCriteriaEvaluation(
    string GoalStatus,
    ImmutableArray<LatticeAcceptanceCriterionAssessment> Criteria)
{
    public ImmutableArray<LatticeAcceptanceCriterionVerificationResult> VerificationResults { get; init; }
        = ImmutableArray<LatticeAcceptanceCriterionVerificationResult>.Empty;

    public ImmutableArray<LatticeAcceptanceCriterionOutstanding> OutstandingCriteria { get; init; }
        = ImmutableArray<LatticeAcceptanceCriterionOutstanding>.Empty;

    public string VerificationStopReason { get; init; } = "NotProvided";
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

public sealed record LatticeAcceptanceCriterionOutstanding(
    string CriterionId,
    string Kind,
    string Status,
    string EvidenceGap,
    ImmutableArray<LatticeAcceptanceCriterionVerificationOption> AvailableVerifiers);

public sealed record LatticeAcceptanceCriterionVerificationOption(
    string ToolId,
    string ToolName,
    string VerifierId,
    string ResultKind,
    string CriterionIdProperty,
    string OutcomeProperty,
    int FreshnessSeconds,
    string RequiredPermissions);
