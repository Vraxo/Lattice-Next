using System.Collections.Immutable;

namespace Lattice.Core.Verification;

public enum AcceptanceCriterionStatus
{
    Satisfied,
    Failed,
    PartiallySatisfied,
    Conflicting,
    Stale,
    Unverified
}

public enum AcceptanceGoalStatus
{
    Verified,
    Failed,
    PartiallyVerified,
    Unverified,
    NotAssessed
}

public sealed record AcceptanceCriterionAssessment(
    AcceptanceCriterion Criterion,
    AcceptanceCriterionStatus Status,
    ImmutableArray<AcceptanceCriterionEvidence> Evidence);

public sealed record AcceptanceCriteriaEvaluation(
    ImmutableArray<AcceptanceCriterionAssessment> Criteria,
    AcceptanceGoalStatus GoalStatus);
