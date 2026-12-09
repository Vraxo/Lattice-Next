using System.Globalization;
using System.Text;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

namespace Lattice.Runtime;

internal static class ObjectiveRecommendationSummaryWriter
{
        internal static void AppendRecommendation(
            StringBuilder output,
            ObjectiveRecommendation recommendation,
            IReadOnlyList<CandidateAssessment> candidates)
        {
            var unresolvedCandidates = candidates
                .Where(candidate => candidate.Feasibility == CandidateFeasibility.Unresolved)
                .Select(candidate => candidate.Candidate.Value)
                .ToArray();
    
            switch (recommendation.Status)
            {
                case ObjectiveRecommendationStatus.NoEligibleCandidates:
                    output.AppendLine("No candidate is currently confirmed eligible under the assessed hard constraints.");
                    if (unresolvedCandidates.Length > 0)
                    {
                        output.Append("  Unresolved candidates still need evidence: ")
                            .AppendLine(string.Join(", ", unresolvedCandidates));
                    }
                    else
                    {
                        AppendInfeasibilityDetails(output, candidates);
                    }
    
                    break;
    
                case ObjectiveRecommendationStatus.OnlyEligibleCandidate:
                    output.Append("Only currently eligible candidate: ")
                        .Append(recommendation.ShortlistedCandidates[0].Value)
                        .AppendLine(".");
                    break;
    
                case ObjectiveRecommendationStatus.UniquePreferenceLeader:
                    output.Append("Only non-dominated eligible candidate on the stated preferences: ")
                        .Append(recommendation.ShortlistedCandidates[0].Value)
                        .AppendLine(".");
                    break;
    
                case ObjectiveRecommendationStatus.MultipleNonDominatedCandidates:
                    output.Append("No unique preference leader; these eligible candidates remain non-dominated: ")
                        .Append(string.Join(", ", recommendation.ShortlistedCandidates.Select(candidate => candidate.Value)))
                        .AppendLine(".");
    
                    break;
            }
    
            if (recommendation.HasIncompletePreferenceEvidence)
            {
                output.AppendLine("  Preference evidence is incomplete, so this shortlist is not a complete comparison.");
            }
    
            if (unresolvedCandidates.Length > 0 &&
                recommendation.Status != ObjectiveRecommendationStatus.NoEligibleCandidates)
            {
                output.Append("  Other candidates remain unresolved and were not included: ")
                    .AppendLine(string.Join(", ", unresolvedCandidates));
            }
        }
    
        private static void AppendInfeasibilityDetails(
            StringBuilder output,
            IReadOnlyList<CandidateAssessment> candidates)
        {
            if (candidates.Count == 0 ||
                candidates.Any(candidate => candidate.Feasibility != CandidateFeasibility.Excluded))
            {
                return;
            }
    
            var blockers = candidates
                .SelectMany(candidate => candidate.Conditions
                    .Where(condition =>
                        condition.Role == ObjectiveConditionRole.HardConstraint &&
                        condition.Status == ObjectiveConditionAssessmentStatus.Violated)
                    .Select(condition => (
                        Candidate: candidate.Candidate.Value,
                        ConditionName: condition.ConditionName)))
                .GroupBy(blocker => blocker.ConditionName, StringComparer.OrdinalIgnoreCase)
                .ToArray();
    
            if (blockers.Length == 0)
            {
                return;
            }
    
            output.AppendLine("Every supplied candidate violates at least one assessed hard constraint.");
    
            foreach (var blocker in blockers)
            {
                var candidateNames = blocker
                    .Select(item => item.Candidate)
                    .Distinct(StringComparer.Ordinal);
    
                output.Append("  - ")
                    .Append(ObjectiveEvaluationFormatter.FormatAttributeName(blocker.Key))
                    .Append(": violated by ")
                    .Append(string.Join(", ", candidateNames))
                    .AppendLine(".");
            }
    
            output.AppendLine("Would you like to relax one of these constraints?");
        }
}
