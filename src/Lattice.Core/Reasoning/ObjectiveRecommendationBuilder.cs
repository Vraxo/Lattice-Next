using System.Collections.Immutable;
using Lattice.Core.Semantics;

namespace Lattice.Core.Reasoning;

/// <summary>
/// Derives the recommendation view over assessed candidates: missing-evidence requests,
/// pairwise preference trade-offs, and the Pareto-style recommendation with dominance.
/// </summary>
internal static class ObjectiveRecommendationBuilder
{
    internal static ImmutableArray<ObjectiveEvidenceRequest> BuildEvidenceRequests(
        ObjectiveFormula objective,
        ImmutableArray<CandidateAssessment> candidates)
    {
        var result = ImmutableArray.CreateBuilder<ObjectiveEvidenceRequest>();

        foreach (var candidate in candidates)
        {
            if (candidate.Feasibility != CandidateFeasibility.Unresolved)
            {
                continue;
            }

            for (var index = 0; index < objective.Conditions.Length; index++)
            {
                var condition = objective.Conditions[index];
                var assessment = candidate.Conditions[index];

                var needsEvidence = assessment.Status is
                    ObjectiveConditionAssessmentStatus.Unknown or
                    ObjectiveConditionAssessmentStatus.Unverified or
                    ObjectiveConditionAssessmentStatus.Stale;

                if (condition.Role != ObjectiveConditionRole.HardConstraint ||
                    condition.Value is null ||
                    !needsEvidence ||
                    (assessment.Status == ObjectiveConditionAssessmentStatus.Unknown &&
                        !assessment.Evidence.IsDefaultOrEmpty) ||
                    string.IsNullOrWhiteSpace(condition.TargetAttribute))
                {
                    continue;
                }

                var attributeName = string.Join(
                    ' ',
                    condition.TargetAttribute.Split('-', StringSplitOptions.RemoveEmptyEntries));
                var prompt = $"What is the {attributeName} for {candidate.Candidate.Value}?";

                result.Add(new ObjectiveEvidenceRequest(
                    candidate.Candidate,
                    condition.Name,
                    condition.TargetAttribute,
                    prompt));
            }
        }

        return result.ToImmutable();
    }

    internal static ImmutableArray<ObjectivePreferenceTradeOff> BuildPreferenceTradeOffs(
        ImmutableArray<CandidateAssessment> candidates)
    {
        var result = ImmutableArray.CreateBuilder<ObjectivePreferenceTradeOff>();
        for (var i = 0; i < candidates.Length; i++)
        {
            var left = candidates[i];
            if (left.Feasibility != CandidateFeasibility.Eligible) continue;
            var leftItems = left.Conditions.Where(x => x.Role == ObjectiveConditionRole.Preference)
                .SelectMany(x => x.Preferences)
                .GroupBy(x => x.Preference, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.Last(), StringComparer.OrdinalIgnoreCase);
            for (var j = i + 1; j < candidates.Length; j++)
            {
                var right = candidates[j];
                if (right.Feasibility != CandidateFeasibility.Eligible) continue;
                var rightItems = right.Conditions.Where(x => x.Role == ObjectiveConditionRole.Preference)
                    .SelectMany(x => x.Preferences)
                .GroupBy(x => x.Preference, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.Last(), StringComparer.OrdinalIgnoreCase);
                foreach (var item in leftItems)
                {
                    if (!rightItems.TryGetValue(item.Key, out var other)) continue;
                    if (item.Value.Status == ObjectiveConditionAssessmentStatus.Satisfied && other.Status == ObjectiveConditionAssessmentStatus.Violated)
                        result.Add(new ObjectivePreferenceTradeOff(item.Key, left.Candidate, right.Candidate, item.Value.Evidence, other.Evidence));
                    else if (other.Status == ObjectiveConditionAssessmentStatus.Satisfied && item.Value.Status == ObjectiveConditionAssessmentStatus.Violated)
                        result.Add(new ObjectivePreferenceTradeOff(item.Key, right.Candidate, left.Candidate, other.Evidence, item.Value.Evidence));
                }
            }
        }
        return result.ToImmutable();
    }
    internal static ObjectiveRecommendation BuildRecommendation(
        ImmutableArray<CandidateAssessment> candidates)
    {
        var eligible = candidates
            .Where(candidate => candidate.Feasibility == CandidateFeasibility.Eligible)
            .ToImmutableArray();

        if (eligible.IsDefaultOrEmpty)
        {
            return new ObjectiveRecommendation(
                ObjectiveRecommendationStatus.NoEligibleCandidates,
                [],
                [],
                HasIncompletePreferenceEvidence: true);
        }

        if (eligible.Length == 1)
        {
            return new ObjectiveRecommendation(
                ObjectiveRecommendationStatus.OnlyEligibleCandidate,
                [eligible[0].Candidate],
                [],
                HasIncompletePreferenceEvidence: HasIncompletePreferences(eligible));
        }

        var preferences = eligible
            .SelectMany(candidate => candidate.Conditions)
            .Where(condition => condition.Role == ObjectiveConditionRole.Preference)
            .SelectMany(condition => condition.Preferences)
            .Select(preference => preference.Preference)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var dominated = eligible
            .Where(candidate => eligible.Any(other =>
                other.Candidate != candidate.Candidate &&
                Dominates(other, candidate, preferences)))
            .Select(candidate => candidate.Candidate)
            .ToImmutableArray();

        var frontier = eligible
            .Where(candidate => !dominated.Contains(candidate.Candidate))
            .Select(candidate => candidate.Candidate)
            .ToImmutableArray();

        return new ObjectiveRecommendation(
            frontier.Length == 1
                ? ObjectiveRecommendationStatus.UniquePreferenceLeader
                : ObjectiveRecommendationStatus.MultipleNonDominatedCandidates,
            frontier,
            dominated,
            HasIncompletePreferenceEvidence: preferences.Length == 0 ||
                HasIncompletePreferences(eligible, preferences));
    }

    private static bool Dominates(
        CandidateAssessment candidate,
        CandidateAssessment other,
        IReadOnlyList<string> preferences)
    {
        if (preferences.Count == 0)
        {
            return false;
        }

        var candidatePreferences = GetPreferenceMap(candidate);
        var otherPreferences = GetPreferenceMap(other);
        var isStrictlyBetter = false;

        foreach (var preference in preferences)
        {
            if (!candidatePreferences.TryGetValue(preference, out var candidateAssessment) ||
                !otherPreferences.TryGetValue(preference, out var otherAssessment))
            {
                return false;
            }

            if (candidateAssessment.Status is not (
                ObjectiveConditionAssessmentStatus.Satisfied or ObjectiveConditionAssessmentStatus.Violated) ||
                otherAssessment.Status is not (
                ObjectiveConditionAssessmentStatus.Satisfied or ObjectiveConditionAssessmentStatus.Violated))
            {
                return false;
            }

            if (candidateAssessment.Status == ObjectiveConditionAssessmentStatus.Violated &&
                otherAssessment.Status == ObjectiveConditionAssessmentStatus.Satisfied)
            {
                return false;
            }

            if (candidateAssessment.Status == ObjectiveConditionAssessmentStatus.Satisfied &&
                otherAssessment.Status == ObjectiveConditionAssessmentStatus.Violated)
            {
                isStrictlyBetter = true;
            }
        }

        return isStrictlyBetter;
    }

    private static Dictionary<string, ObjectivePreferenceAssessment> GetPreferenceMap(
        CandidateAssessment candidate) =>
        candidate.Conditions
            .Where(condition => condition.Role == ObjectiveConditionRole.Preference)
            .SelectMany(condition => condition.Preferences)
            .GroupBy(preference => preference.Preference, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Last(), StringComparer.OrdinalIgnoreCase);

    private static bool HasIncompletePreferences(ImmutableArray<CandidateAssessment> candidates) =>
        HasIncompletePreferences(
            candidates,
            candidates.SelectMany(candidate => candidate.Conditions)
                .Where(condition => condition.Role == ObjectiveConditionRole.Preference)
                .SelectMany(condition => condition.Preferences)
                .Select(preference => preference.Preference)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray());

    private static bool HasIncompletePreferences(
        ImmutableArray<CandidateAssessment> candidates,
        IReadOnlyList<string> preferences)
    {
        if (preferences.Count == 0)
        {
            return true;
        }

        return candidates.Any(candidate =>
        {
            var assessments = GetPreferenceMap(candidate);
            return preferences.Any(preference =>
                !assessments.TryGetValue(preference, out var assessment) ||
                assessment.Status is not (
                    ObjectiveConditionAssessmentStatus.Satisfied or ObjectiveConditionAssessmentStatus.Violated));
        });
    }
}
