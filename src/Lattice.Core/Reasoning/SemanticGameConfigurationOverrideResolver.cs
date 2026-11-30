using System.Collections.Immutable;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Lattice.Core.Reasoning;

/// <summary>
/// Extracts numeric overrides only when a request explicitly names a profile property using its declared
/// identifier words. It does not infer values from unrelated numbers or choose between repeated values.
/// </summary>
public static class SemanticGameConfigurationOverrideResolver
{
    private static readonly HashSet<string> NonSemanticPropertyWords = new(StringComparer.Ordinal)
    {
        "pixels", "pixel", "value", "per", "frame"
    };

    public static bool TryExtract(
        SemanticGameProfile profile,
        string? request,
        out ImmutableDictionary<string, string> overrides,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(profile);
        overrides = ImmutableDictionary<string, string>.Empty.WithComparers(StringComparer.Ordinal);
        error = null;
        if (string.IsNullOrWhiteSpace(request))
        {
            return true;
        }

        var extracted = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
        foreach (var propertyGroup in profile.Configuration
            .GroupBy(assertion => assertion.Property, StringComparer.Ordinal))
        {
            var words = propertyGroup.Key.Split('-', StringSplitOptions.RemoveEmptyEntries)
                .Where(word => !NonSemanticPropertyWords.Contains(word))
                .ToArray();
            if (words.Length == 0)
            {
                continue;
            }

            var propertyPhrase = string.Join(@"[\s-]+", words.Select(Regex.Escape));
            var pattern = $"(?<![\\p{{L}}\\p{{N}}_]){propertyPhrase}(?![\\p{{L}}\\p{{N}}_])" +
                @"(?:\s+(?:of|is|to|at))?\s*(?<values>-?\d+(?:\.\d+)?(?:\s*(?:,|and)\s*-?\d+(?:\.\d+)?)*)";
            var matches = Regex.Matches(request, pattern,
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (matches.Count > 1)
            {
                error = $"The request gives more than one explicit value for '{propertyGroup.Key}'.";
                return false;
            }

            if (matches.Count == 1)
            {
                var values = Regex.Matches(matches[0].Groups["values"].Value, @"-?\d+(?:\.\d+)?");
                if (values.Count != 1)
                {
                    error = $"The request gives more than one explicit value for '{propertyGroup.Key}'.";
                    return false;
                }

                var value = values[0].Value;
                if (!decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out _))
                {
                    error = $"The explicit value for '{propertyGroup.Key}' is not a supported number.";
                    return false;
                }

                extracted[propertyGroup.Key] = value;
            }
        }

        var winningScoreProperties = profile.Configuration
            .Select(assertion => assertion.Property)
            .Where(property => property == "winning-score-value")
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (winningScoreProperties.Length == 1)
        {
            var winningScoreMentions = Regex.Matches(request,
                @"(?<![\p{L}\p{N}_])first(?:\s+[\p{L}\p{N}-]+){0,3}\s+to\s+(?<values>-?\d+(?:\.\d+)?)(?:\s+points?)?\s+wins?(?![\p{L}\p{N}_])",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (winningScoreMentions.Count > 1)
            {
                error = "The request gives more than one explicit winning score.";
                return false;
            }

            if (winningScoreMentions.Count == 1)
            {
                var value = winningScoreMentions[0].Groups["values"].Value;
                if (extracted.TryGetValue(winningScoreProperties[0], out var propertyValue) &&
                    propertyValue != value)
                {
                    error = "The request gives conflicting explicit winning scores.";
                    return false;
                }

                extracted[winningScoreProperties[0]] = value;
            }
        }

        overrides = extracted.ToImmutable();
        return true;
    }
}
