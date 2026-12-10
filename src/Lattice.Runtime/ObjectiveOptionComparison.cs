using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

namespace Lattice.Runtime;

/// <summary>
/// Comparative analysis over a candidate set: shared satisfied requirements and preferences,
/// and the cheaper-and-shorter option comparison that the recommendation opening relies on.
/// </summary>
internal static class ObjectiveOptionComparison
{
    internal static string[] GetSharedSatisfiedRequirements(IReadOnlyList<CandidateAssessment> options)
    {
        var first = options[0].Conditions
            .Where(condition =>
                condition.Role == ObjectiveConditionRole.HardConstraint &&
                condition.Status == ObjectiveConditionAssessmentStatus.Satisfied)
            .Select(condition => condition.ConditionName)
            .ToArray();

        return first
            .Where(name => options.Skip(1).All(candidate => candidate.Conditions.Any(condition =>
                condition.Role == ObjectiveConditionRole.HardConstraint &&
                condition.ConditionName.Equals(name, StringComparison.OrdinalIgnoreCase) &&
                condition.Status == ObjectiveConditionAssessmentStatus.Satisfied)))
            .Select(name => name.ToLowerInvariant() switch
            {
                "spending-limit" => "fit your budget",
                "transport" => "meet your transport requirements",
                "origin" => "use your chosen starting point",
                "time-window" => "fit your time window",
                _ => $"meet your {ObjectiveDisplayText.FormatAttributeName(name)} requirement"
            })
            .ToArray();
    }

    internal static string[] GetSharedSatisfiedPreferences(IReadOnlyList<CandidateAssessment> options)
    {
        var preferences = options
            .Select(candidate => candidate.Conditions
                .Where(condition => condition.Role == ObjectiveConditionRole.Preference)
                .SelectMany(condition => condition.Preferences)
                .Where(preference => preference.Status == ObjectiveConditionAssessmentStatus.Satisfied)
                .Select(preference => preference.Preference)
                .ToHashSet(StringComparer.OrdinalIgnoreCase))
            .ToArray();

        return preferences.Length == 0
            ? []
            : preferences[0]
                .Where(preference => preferences.Skip(1).All(candidatePreferences => candidatePreferences.Contains(preference)))
                .ToArray();
    }

    internal static CandidateAssessment? FindCheaperAndShorterOption(IReadOnlyList<CandidateAssessment> options)
    {
        var comparisons = options
            .Select(candidate => (
                Candidate: candidate,
                Cost: GetComparableCost(candidate),
                Duration: GetScheduledDuration(candidate)))
            .ToArray();

        if (comparisons.Any(item => item.Cost is null || item.Duration is null))
        {
            return null;
        }

        var cheapest = comparisons.Min(item => item.Cost!.Value);
        var shortest = comparisons.Min(item => item.Duration!.Value);
        var best = comparisons
            .Where(item => item.Cost == cheapest && item.Duration == shortest)
            .ToArray();

        return best.Length == 1 ? best[0].Candidate : null;
    }

    private static decimal? GetComparableCost(CandidateAssessment candidate)
    {
        var money = candidate.Highlights
            .Select(highlight => highlight.Value)
            .OfType<ObjectiveMoneyValue>()
            .ToArray();

        if (money.Length == 0 || money.Select(value => value.CurrencySymbol).Distinct(StringComparer.Ordinal).Count() != 1)
        {
            return null;
        }

        return money.Sum(value => value.Amount);
    }

    private static int? GetScheduledDuration(CandidateAssessment candidate)
    {
        var stages = candidate.Conditions
            .SelectMany(condition => condition.TemporalWitness)
            .OrderBy(stage => stage.Index)
            .ToArray();

        if (stages.Length == 0)
        {
            return null;
        }

        return (int)(stages[^1].End - stages[0].Start).TotalMinutes;
    }
}
