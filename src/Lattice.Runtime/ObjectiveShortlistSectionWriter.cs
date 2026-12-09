using System.Globalization;
using System.Text;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

namespace Lattice.Runtime;

internal static class ObjectiveShortlistSectionWriter
{
        internal static void AppendShortlistedOptions(
            StringBuilder output,
            ObjectiveRecommendation recommendation,
            IReadOnlyList<CandidateAssessment> candidates)
        {
            var options = recommendation.ShortlistedCandidates
                .Select(name => candidates.FirstOrDefault(candidate => candidate.Candidate == name))
                .Where(candidate => candidate is not null)
                .Cast<CandidateAssessment>()
                .ToArray();
    
            if (options.Length == 0)
            {
                var knownCandidates = candidates
                    .Where(candidate => !candidate.Highlights.IsDefaultOrEmpty)
                    .ToArray();
    
                if (knownCandidates.Length > 0)
                {
                    output.AppendLine("Known candidate details (not recommendations):");
                    foreach (var candidate in knownCandidates)
                    {
                        output.Append("- ").AppendLine(candidate.Candidate.Value);
                        foreach (var highlight in candidate.Highlights)
                        {
                            foreach (var source in highlight.Sources)
                            {
                                output.Append("  ")
                                    .Append(ObjectiveEvaluationFormatter.FormatAttributeName(highlight.Name.Value))
                                    .Append(": ")
                                    .AppendLine(source.SourceText);
                            }
                        }
                    }
                }
    
                return;
            }
    
            output.AppendLine("Shortlisted options (not ranked):");
            var hasTimetable = false;
            var hasUnscheduledGap = false;
    
            foreach (var candidate in options)
            {
                output.Append("- ").AppendLine(candidate.Candidate.Value);
    
                foreach (var highlight in candidate.Highlights)
                {
                    foreach (var source in highlight.Sources)
                    {
                        output.Append("  ")
                            .Append(ObjectiveEvaluationFormatter.FormatAttributeName(highlight.Name.Value))
                            .Append(": ")
                            .AppendLine(source.SourceText);
                    }
                }
    
                var stages = candidate.Conditions
                    .SelectMany(condition => condition.TemporalWitness)
                    .ToArray();
    
                if (stages.Length == 0)
                {
                    continue;
                }
    
                hasTimetable = true;
                output.AppendLine("  Feasible timetable:");
                TimeOnly? previousEnd = null;
    
                foreach (var stage in stages)
                {
                    if (previousEnd.HasValue && stage.Start > previousEnd.Value)
                    {
                        hasUnscheduledGap = true;
                        output.Append("    Unscheduled time: ")
                            .Append(previousEnd.Value.ToString("HH:mm", CultureInfo.InvariantCulture))
                            .Append('–')
                            .AppendLine(stage.Start.ToString("HH:mm", CultureInfo.InvariantCulture));
                    }
    
                    output.Append("    Stage ")
                        .Append(stage.Index)
                        .Append(": ")
                        .Append(stage.Start.ToString("HH:mm", CultureInfo.InvariantCulture))
                        .Append('–')
                        .Append(stage.End.ToString("HH:mm", CultureInfo.InvariantCulture))
                        .Append(" — ")
                        .Append(ObjectiveEvaluationFormatter.FormatAttributeName(stage.DurationAttribute))
                        .Append(" (")
                        .Append(stage.DurationMinutes)
                        .AppendLine(" min).");
    
                    previousEnd = stage.End;
                }
            }
    
            if (hasTimetable)
            {
                output.AppendLine("Timetables minimize idle time between stages; they are not ranked by other priorities.");
            }
    
            if (hasUnscheduledGap)
            {
                output.AppendLine("Assumptions: unscheduled gaps are left flexible; no additional activity or meal slot is assumed.");
            }
        }
}
