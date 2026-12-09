using System.Globalization;
using System.Text;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

namespace Lattice.Runtime;

internal static class ObjectiveDecisionSummaryWriter
{
        internal static void AppendDecisionSummary(
            StringBuilder output,
            ObjectiveEvaluation evaluation)
        {
            var recommendation = evaluation.Recommendation;
            var options = recommendation.ShortlistedCandidates
                .Select(name => evaluation.Candidates.FirstOrDefault(candidate => candidate.Candidate == name))
                .Where(candidate => candidate is not null)
                .Cast<CandidateAssessment>()
                .ToArray();
    
            output.AppendLine("Decision summary:");
    
            var candidatesWithPendingRequests = evaluation.EvidenceRequests
                .Select(request => request.Candidate.Value)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var preferenceCandidates = options.Length > 0
                ? options
                : evaluation.Candidates
                    .Where(candidate => !candidatesWithPendingRequests.Contains(candidate.Candidate.Value))
                    .ToArray();
    
            if (options.Length > 0)
            {
                if (options.All(candidate => candidate.Feasibility == CandidateFeasibility.Eligible))
                {
                    output.AppendLine("Confirmed: all shortlisted options satisfy the assessed hard constraints.");
                }
                else
                {
                    output.AppendLine("Confirmed: the shortlist contains options with no known hard-constraint violation.");
                }
            }
    
            var preferenceEvidence = preferenceCandidates
                .SelectMany(candidate => candidate.Conditions
                    .Where(condition => condition.Role == ObjectiveConditionRole.Preference)
                    .SelectMany(condition => condition.Preferences.Select(preference =>
                        (Candidate: candidate.Candidate.Value, preference.Preference, preference.Status))))
                .ToArray();
    
            var unknownPreferences = preferenceEvidence
                .Where(item => item.Status is ObjectiveConditionAssessmentStatus.Unknown or ObjectiveConditionAssessmentStatus.Unverified or ObjectiveConditionAssessmentStatus.Stale or ObjectiveConditionAssessmentStatus.Conflicting)
                .GroupBy(item => item.Preference, StringComparer.OrdinalIgnoreCase)
                .Select(group =>
                    $"{ObjectiveEvaluationFormatter.FormatAttributeName(group.Key)} ({string.Join(", ", group.Select(item => item.Candidate).Distinct(StringComparer.Ordinal))})")
                .ToArray();
    
            if (unknownPreferences.Length > 0)
            {
                output.Append("Still unresolved: ")
                    .Append(string.Join("; ", unknownPreferences))
                    .AppendLine(".");
            }
            else if (preferenceEvidence.Length > 0)
            {
                output.AppendLine("Unknowns: no missing or conflicting evidence for the stated preferences of shortlisted options.");
            }
    
            var violatedPreferences = preferenceEvidence
                .Where(item => item.Status == ObjectiveConditionAssessmentStatus.Violated)
                .GroupBy(item => item.Preference, StringComparer.OrdinalIgnoreCase)
                .Select(group =>
                    $"{ObjectiveEvaluationFormatter.FormatAttributeName(group.Key)} ({string.Join(", ", group.Select(item => item.Candidate).Distinct(StringComparer.Ordinal))})")
                .ToArray();
    
            if (violatedPreferences.Length > 0)
            {
                output.Append("Known preference mismatches: ")
                    .Append(string.Join("; ", violatedPreferences))
                    .AppendLine(".");
            }
    
            if (evaluation.EvidenceRequests.Length > 0)
            {
                if (ObjectiveEvaluationFormatter.CanProceedWithShortlist(evaluation))
                {
                    output.AppendLine("Additional candidate details are optional; the current shortlist is supported without them.");
                }
                else
                {
                    output.AppendLine("Next step: answer the missing candidate detail above.");
                    return;
                }
            }
    
            if (options.Length == 0)
            {
                if (evaluation.Candidates.All(candidate => candidate.Feasibility == CandidateFeasibility.Excluded))
                {
                    return;
                }
    
                output.AppendLine("Next step: resolve missing or conflicting hard-constraint evidence before choosing an option.");
                return;
            }
    
            var allPreferencesSatisfied = preferenceEvidence.Length > 0 &&
                preferenceEvidence.All(item => item.Status == ObjectiveConditionAssessmentStatus.Satisfied);
            var shortlistedNames = recommendation.ShortlistedCandidates.ToHashSet();
            var hasTradeOff = evaluation.PreferenceTradeOffs.Any(tradeOff =>
                shortlistedNames.Contains(tradeOff.CandidateWithPositiveEvidence) &&
                shortlistedNames.Contains(tradeOff.CandidateWithContraryEvidence));
    
            if (allPreferencesSatisfied && options.Length > 1)
            {
                output.AppendLine("All shortlisted candidates satisfy the stated preferences. Cost and travel time are shown, but neither is used to rank options because no such priority was stated.");
                output.AppendLine("No preference-based winner is established.");
            }
            else if (hasTradeOff)
            {
                output.AppendLine("Different options have evidence-backed advantages on different preferences; no weights are assumed.");
            }
            else if (recommendation.HasIncompletePreferenceEvidence)
            {
                output.AppendLine("Preference evidence is incomplete, so the shortlist is provisional.");
            }
    
            switch (recommendation.Status)
            {
                case ObjectiveRecommendationStatus.MultipleNonDominatedCandidates:
                    if (allPreferencesSatisfied)
                    {
                        output.AppendLine("Next step: choose one of the shortlisted options, or state an additional priority to distinguish them.");
                    }
                    else if (hasTradeOff)
                    {
                        output.AppendLine("Next step: tell me which preference should take priority.");
                    }
                    else
                    {
                        output.AppendLine("Next step: provide more preference evidence or choose based on the information currently available.");
                    }
    
                    break;
    
                case ObjectiveRecommendationStatus.OnlyEligibleCandidate:
                    output.AppendLine(violatedPreferences.Length > 0
                        ? "Next step: decide whether to accept that preference compromise or relax a hard constraint."
                        : recommendation.HasIncompletePreferenceEvidence
                            ? "Next step: provide evidence for the remaining preferences or confirm whether the current option is acceptable."
                            : "Next step: confirm whether this option is acceptable.");
                    break;
    
                case ObjectiveRecommendationStatus.UniquePreferenceLeader:
                    output.AppendLine("Next step: review the leading option and confirm whether it is acceptable.");
                    break;
    
            }
        }
}
