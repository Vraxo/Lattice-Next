using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Lattice.Core.Generation;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

namespace Lattice.Core.Language;

internal static class TaskPlanRequestPatterns
{
    private static readonly Regex LearningPathPattern = new(
        @"^\s*How can I learn to (?<skill>[A-Za-z][A-Za-z-]*) (?<target>.+?)\??\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex RoadTripPlanPattern = new(
        @"^\s*Plan\s+for\s+(?<duration>(?:a\s+)?(?:one|two|three|four|five|six|seven|[0-9]+)[ -]days?)\s+road trip(?:\s+for\s+(?<occasion>.+?))?(?:\s+from\s+(?<origin>[^.!?]+?))?[.!?]?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static bool TryParseLearningPath(
        string source,
        string sourceText,
        out SemanticUtterance? utterance)
    {
        utterance = null;
        var match = LearningPathPattern.Match(source);
        if (!match.Success ||
            !match.Groups["skill"].Value.StartsWith("optimiz", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var target = match.Groups["target"].Value.Trim().ToLowerInvariant();
        var supportsSeo = target.Contains("webpage for search engines", StringComparison.Ordinal);

        var formula = new TaskRequestFormula(
            TaskRequestAction.Plan,
            supportsSeo ? "search-engine-optimization" : "unsupported-learning-path",
            supportsSeo ? "webpage" : target,
            "learning-path",
            null,
            ImmutableArray.Create("beginner", "practical-exercises"));

        utterance = new SemanticUtterance(
            UtteranceKind.TaskRequest,
            formula,
            sourceText.Trim());
        return true;
    }
    internal static bool TryParseRoadTripPlan(
        string source,
        string sourceText,
        out SemanticUtterance? utterance)
    {
        utterance = null;
        var match = RoadTripPlanPattern.Match(source);

        if (!match.Success || !match.Groups["origin"].Success)
        {
            return false;
        }

        var durationToken = match.Groups["duration"].Value
            .Replace("a ", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace(" days", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace(" day", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Trim();
        var dayCount = durationToken.ToLowerInvariant() switch
        {
            "one" => 1,
            "two" => 2,
            "three" => 3,
            "four" => 4,
            "five" => 5,
            "six" => 6,
            "seven" => 7,
            _ => int.TryParse(durationToken, out var numericDays) ? numericDays : 0
        };
        var duration = $"{dayCount}-day";
        var occasion = match.Groups["occasion"].Success
            ? match.Groups["occasion"].Value.Trim()
            : null;
        var requirements = ImmutableArray.Create("road-trip");

        var formula = new TaskRequestFormula(
            TaskRequestAction.Plan,
            "road-trip",
            match.Groups["origin"].Value.Trim(),
            duration,
            occasion,
            requirements);

        utterance = new SemanticUtterance(
            UtteranceKind.TaskRequest,
            formula,
            sourceText.Trim());
        return true;
    }
}
