using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Lattice.Core.Generation;
using Lattice.Core.Reasoning;
using Lattice.Core.Semantics;

namespace Lattice.Core.Language;

internal static class TaskRecommendRequestPatterns
{
    private static readonly Regex RecommendationRequestPattern = new(
        @"^\s*(?:I would like to|I'd like to)\s+(?<purpose>[^.!?]+)[.!?]\s*(?:Which|What)\s+(?<subject>[^?]+?)\s+(?:do|would)\s+you\s+recommend\s+for\s+this\s+purpose\?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static bool TryParseRecommendationRequest(
        string source,
        string sourceText,
        out SemanticUtterance? utterance)
    {
        utterance = null;
        var match = RecommendationRequestPattern.Match(source);

        if (!match.Success)
        {
            return false;
        }

        var purpose = match.Groups["purpose"].Value.Trim();
        var subject = match.Groups["subject"].Value.Trim().ToLowerInvariant();
        var requirements = ImmutableArray.CreateBuilder<string>();

        if (subject.Contains("open-source", StringComparison.Ordinal))
        {
            requirements.Add("open-source");
        }

        // The languages this system declares come from the generation packs, so a purpose that names one asks
        // for that language's ecosystem without this parser spelling any language itself.
        foreach (var language in GenerationLanguages.Names)
        {
            if (purpose.Contains(language, StringComparison.OrdinalIgnoreCase))
            {
                requirements.Add(language);
            }
        }

        if (purpose.Contains("simulation", StringComparison.OrdinalIgnoreCase) ||
            purpose.Contains("unit operation", StringComparison.OrdinalIgnoreCase))
        {
            requirements.Add("process-simulation");
        }

        if (purpose.Contains("optim", StringComparison.OrdinalIgnoreCase))
        {
            requirements.Add("optimization");
        }

        var formula = new TaskRequestFormula(
            TaskRequestAction.Recommend,
            subject.Replace(' ', '-'),
            purpose,
            null,
            null,
            requirements.ToImmutable());

        utterance = new SemanticUtterance(
            UtteranceKind.TaskRequest,
            formula,
            sourceText.Trim());
        return true;
    }
}
