using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Lattice.Core.Generation;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

namespace Lattice.Core.Language;

internal static class TaskExploreRequestPatterns
{
    private static readonly Regex BrainstormUsesPattern = new(
        @"^\s*What are (?<count>[0-9]+) potential uses for an empty (?<object>[^?]+?)\??\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex HobbyExplorationPattern = new(
        @"^\s*(?:I want to start doing|I would like to start doing|I'd like to start doing|I want to take up)\s+(?<hobby>[^,.?]+?)(?:\s+as a hobby)?\s*,?\s*(?:any suggestions.*|what could I do.*|what can I do.*)?[?.!]*\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static bool TryParseHobbyExploration(
        string source,
        string sourceText,
        out SemanticUtterance? utterance)
    {
        utterance = null;
        var match = HobbyExplorationPattern.Match(source);

        if (!match.Success)
        {
            return false;
        }

        var hobby = SemanticWorldModel.Normalize(match.Groups["hobby"].Value);
        if (hobby.Length == 0)
        {
            return false;
        }

        var formula = new TaskRequestFormula(
            TaskRequestAction.Explore,
            hobby,
            "hobby",
            "starter-activities",
            null,
            ImmutableArray<string>.Empty);

        utterance = new SemanticUtterance(
            UtteranceKind.TaskRequest,
            formula,
            sourceText.Trim());
        return true;
    }
    internal static bool TryParseBrainstormUses(
        string source,
        string sourceText,
        out SemanticUtterance? utterance)
    {
        utterance = null;
        var match = BrainstormUsesPattern.Match(source);

        if (!match.Success ||
            !int.TryParse(match.Groups["count"].Value, out var count) ||
            count is < 1 or > 10)
        {
            return false;
        }

        var objectPhrase = match.Groups["object"].Value.Trim();
        var subject = objectPhrase;
        string? context = null;

        if (objectPhrase.Equals("can", StringComparison.OrdinalIgnoreCase) ||
            objectPhrase.EndsWith(" can", StringComparison.OrdinalIgnoreCase))
        {
            subject = "beverage-can";
            var brand = objectPhrase[..^3].Trim();
            if (brand.Length > 0)
            {
                context = string.Join(
                    '-',
                    brand.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                    .ToLowerInvariant();
            }
        }
        else
        {
            subject = string.Join(
                '-',
                objectPhrase.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                .ToLowerInvariant();
        }

        var formula = new TaskRequestFormula(
            TaskRequestAction.Brainstorm,
            subject,
            context,
            $"{count}-ideas",
            "potential-uses",
            ImmutableArray.Create("potential-uses"));

        utterance = new SemanticUtterance(
            UtteranceKind.TaskRequest,
            formula,
            sourceText.Trim());
        return true;
    }
}
