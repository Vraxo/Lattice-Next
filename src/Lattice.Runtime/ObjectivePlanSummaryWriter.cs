using System.Globalization;
using System.Text;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

namespace Lattice.Runtime;

internal static class ObjectivePlanSummaryWriter
{
        internal static void AppendPlanSummary(StringBuilder output, ObjectiveEvaluation evaluation)
        {
            var options = evaluation.Recommendation.ShortlistedCandidates
                .Select(name => evaluation.Candidates.FirstOrDefault(candidate => candidate.Candidate == name))
                .Where(candidate => candidate is not null)
                .Cast<CandidateAssessment>()
                .ToArray();
    
            if (options.Length == 0 ||
                !options.Any(candidate => candidate.Conditions
                    .SelectMany(condition => condition.TemporalWitness)
                    .Any()))
            {
                return;
            }
    
            output.AppendLine("Plan summary (based on supplied evidence):");
            output.Append("  Supported details: ")
                .Append(string.Join(", ", options.Select(candidate => candidate.Candidate.Value)))
                .AppendLine("; feasible timetable stages are listed above.");
    
            output.AppendLine("  Assumptions: no additional assumptions were introduced. The timetable minimizes idle time between stages using supplied data; it is not live-verified.");
    
            var unresolvedCandidates = evaluation.Candidates
                .Where(candidate => candidate.Feasibility == CandidateFeasibility.Unresolved)
                .Select(candidate => $"{candidate.Candidate.Value}: hard-constraint evidence is unresolved");
            var unresolvedConditions = options
                .SelectMany(candidate => candidate.Conditions
                    .Where(condition => condition.Status is ObjectiveConditionAssessmentStatus.Unknown or ObjectiveConditionAssessmentStatus.Unverified or ObjectiveConditionAssessmentStatus.Stale or ObjectiveConditionAssessmentStatus.Conflicting)
                    .Select(condition => $"{candidate.Candidate.Value}: {condition.ConditionName} is {ObjectiveEvaluationFormatter.DescribeStatus(condition.Status)}"));
            var unresolvedPreferences = options
                .SelectMany(candidate => candidate.Conditions
                    .SelectMany(condition => condition.Preferences
                        .Where(preference => preference.Status is ObjectiveConditionAssessmentStatus.Unknown or ObjectiveConditionAssessmentStatus.Unverified or ObjectiveConditionAssessmentStatus.Stale or ObjectiveConditionAssessmentStatus.Conflicting)
                        .Select(preference => $"{candidate.Candidate.Value}: {preference.Preference} is {ObjectiveEvaluationFormatter.DescribeStatus(preference.Status)}")));
            var unknowns = unresolvedCandidates
                .Concat(unresolvedConditions)
                .Concat(unresolvedPreferences)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
    
            output.Append("  Unknowns: ");
            if (unknowns.Length > 0)
            {
                output.Append(string.Join("; ", unknowns)).Append(". ");
            }
            else
            {
                output.Append("no assessed candidate constraint or preference remains unresolved. ");
            }
    
            output.AppendLine("Live availability, current opening hours, transport departures, weather, and booking requirements are not verified by this evaluation.");
    
            output.Append("  Your actions: ");
            if (evaluation.EvidenceRequests.Length > 0)
            {
                output.Append(ObjectiveEvaluationFormatter.CanProceedWithShortlist(evaluation)
                    ? "optionally answer the additional candidate-evidence request; "
                    : "answer the outstanding evidence request above; ");
            }
    
            output.AppendLine("verify live details before acting and complete any required booking yourself. No booking has been made.");
        }
}
