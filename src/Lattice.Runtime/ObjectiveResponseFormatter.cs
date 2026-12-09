using System.Globalization;
using System.Text;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

namespace Lattice.Runtime;

internal static class ObjectiveResponseFormatter
{
    public static string? Format(ObjectiveEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(evaluation);

        if (evaluation.Candidates.IsDefaultOrEmpty)
        {
            return null;
        }

        var options = evaluation.Recommendation.ShortlistedCandidates
            .Select(name => evaluation.Candidates.FirstOrDefault(candidate => candidate.Candidate == name))
            .Where(candidate => candidate is not null)
            .Cast<CandidateAssessment>()
            .ToArray();
        var output = new StringBuilder();

        if (options.Length == 0)
        {
            ObjectiveResponseSections.AppendNoRecommendation(output, evaluation);
            return output.ToString().TrimEnd();
        }

        ObjectiveResponseSections.AppendOpening(output, evaluation, options);
        ObjectiveResponseSections.AppendOptions(output, options);
        ObjectiveResponseSections.AppendPreferenceTradeOff(output, evaluation, options);
        ObjectiveResponseSections.AppendPreferenceMismatches(output, evaluation, options);
        ObjectiveResponseSections.AppendOptionalCandidates(output, evaluation, options);
        ObjectiveResponseSections.AppendSinglePendingEvidenceRequest(output, evaluation);

        if (evaluation.Recommendation.HasIncompletePreferenceEvidence)
        {
            output.AppendLine("The comparison is provisional because some preference details are still unknown.");
        }

        var hasTimetable = options.Any(candidate => candidate.Conditions.Any(condition => !condition.TemporalWitness.IsDefaultOrEmpty));
        var hasPrices = options.Any(candidate => candidate.Highlights.Any(highlight => highlight.Value is ObjectiveMoneyValue));

        if (hasTimetable)
        {
            output.AppendLine();
            output.AppendLine("Note: These times and costs come from the supplied information, not live checks. Verify transport departures and opening hours before leaving. No booking has been made.");
        }
        else if (hasPrices)
        {
            output.AppendLine();
            output.AppendLine("Note: Prices are based on supplied information, not live checks. Verify current prices and availability before deciding.");
        }

        return output.ToString().TrimEnd();
    }
}
