using System.Collections.Immutable;

namespace Lattice.Core.Verification;

/// <summary>
/// Conservatively aggregates explicitly associated, freshness-bounded tool observations.
/// It does not interpret free-form model claims or decide which observations prove a criterion.
/// </summary>
public sealed class AcceptanceCriteriaEvaluator
{
    public AcceptanceCriteriaEvaluation Evaluate(
        IEnumerable<AcceptanceCriterion> criteria,
        IEnumerable<AcceptanceCriterionEvidence> evidence,
        DateTimeOffset asOfUtc)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        ArgumentNullException.ThrowIfNull(evidence);

        var criterionList = criteria.ToImmutableArray();
        var evidenceList = evidence.ToImmutableArray();
        ValidateCriteria(criterionList);
        ValidateEvidence(evidenceList, criterionList);

        var assessments = criterionList
            .Select(criterion => EvaluateCriterion(
                criterion,
                evidenceList.Where(item => item.CriterionId == criterion.Id).ToImmutableArray(),
                asOfUtc))
            .ToImmutableArray();

        return new AcceptanceCriteriaEvaluation(assessments, EvaluateGoal(assessments));
    }

    private static AcceptanceCriterionAssessment EvaluateCriterion(
        AcceptanceCriterion criterion,
        ImmutableArray<AcceptanceCriterionEvidence> evidence,
        DateTimeOffset asOfUtc)
    {
        var fresh = evidence
            .Where(item => item.ObservedAt <= asOfUtc && item.FreshUntil > asOfUtc)
            .ToImmutableArray();

        if (fresh.IsDefaultOrEmpty)
        {
            return new AcceptanceCriterionAssessment(
                criterion,
                evidence.Any(item => item.ObservedAt <= asOfUtc)
                    ? AcceptanceCriterionStatus.Stale
                    : AcceptanceCriterionStatus.Unverified,
                evidence);
        }

        var outcomes = fresh.Select(item => item.Outcome).Distinct().ToArray();
        var status = outcomes.Length > 1
            ? AcceptanceCriterionStatus.Conflicting
            : outcomes[0] switch
            {
                AcceptanceCriterionEvidenceOutcome.Satisfied => AcceptanceCriterionStatus.Satisfied,
                AcceptanceCriterionEvidenceOutcome.Failed => AcceptanceCriterionStatus.Failed,
                AcceptanceCriterionEvidenceOutcome.Partial => AcceptanceCriterionStatus.PartiallySatisfied,
                _ => AcceptanceCriterionStatus.Unverified
            };

        return new AcceptanceCriterionAssessment(criterion, status, fresh);
    }

    private static AcceptanceGoalStatus EvaluateGoal(
        ImmutableArray<AcceptanceCriterionAssessment> assessments)
    {
        var required = assessments
            .Where(item => item.Criterion.IsRequired)
            .ToArray();

        if (required.Length == 0)
        {
            return AcceptanceGoalStatus.NotAssessed;
        }

        if (required.Any(item => item.Status == AcceptanceCriterionStatus.Failed))
        {
            return AcceptanceGoalStatus.Failed;
        }

        if (required.All(item => item.Status == AcceptanceCriterionStatus.Satisfied))
        {
            return AcceptanceGoalStatus.Verified;
        }

        if (required.Any(item => item.Status is
            AcceptanceCriterionStatus.Satisfied or AcceptanceCriterionStatus.PartiallySatisfied))
        {
            return AcceptanceGoalStatus.PartiallyVerified;
        }

        return AcceptanceGoalStatus.Unverified;
    }

    private static void ValidateCriteria(ImmutableArray<AcceptanceCriterion> criteria)
    {
        if (criteria.Any(item =>
            string.IsNullOrWhiteSpace(item.Id) ||
            string.IsNullOrWhiteSpace(item.Description)))
        {
            throw new ArgumentException("Every acceptance criterion needs an ID and description.", nameof(criteria));
        }

        if (criteria.Select(item => item.Id).Distinct(StringComparer.Ordinal).Count() != criteria.Length)
        {
            throw new ArgumentException("Acceptance criterion IDs must be unique.", nameof(criteria));
        }
    }

    private static void ValidateEvidence(
        ImmutableArray<AcceptanceCriterionEvidence> evidence,
        ImmutableArray<AcceptanceCriterion> criteria)
    {
        var criteriaById = criteria.ToDictionary(item => item.Id, StringComparer.Ordinal);

        if (evidence.Any(item =>
            string.IsNullOrWhiteSpace(item.CriterionId) ||
            string.IsNullOrWhiteSpace(item.ToolId) ||
            string.IsNullOrWhiteSpace(item.ToolCallId) ||
            !criteriaById.TryGetValue(item.CriterionId, out var criterion) ||
            item.FreshUntil <= item.ObservedAt ||
            !Enum.IsDefined(item.Outcome) ||
            (item.VerifierId is null) != (item.ResultKind is null) ||
            item.VerifierId is { } verifierId &&
            (string.IsNullOrWhiteSpace(verifierId) || verifierId.Length > 64) ||
            item.ResultKind is { } resultKind &&
            (!Enum.IsDefined(resultKind) ||
             !VerificationResultCompatibility.IsCompatible(resultKind, criterion.Kind))))
        {
            throw new ArgumentException(
                "Evidence must reference a known criterion and include tool/call provenance with a valid freshness window.",
                nameof(evidence));
        }
    }
}
