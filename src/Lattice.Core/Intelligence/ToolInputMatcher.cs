using System.Collections.Immutable;
using System.Globalization;
using System.Text.RegularExpressions;
using Lattice.Core.Tools;

namespace Lattice.Core.Intelligence;

/// <summary>Matches one input against a manifest intent's literal words and reads its slots.</summary>
internal static class ToolInputMatcher
{
    private const int MaximumMatchCandidates = 1024;
    private const int MaximumMatchSteps = 100_000;

    internal static bool TryMatch(
        ToolIntentDefinition definition,
        string input,
        out MatchedToolIntent matched)
    {
        matched = new MatchedToolIntent(
            definition,
            new Dictionary<string, object?>(StringComparer.Ordinal));

        if (!ToolIntentPatternParser.TryParse(definition.Pattern, out var parts))
        {
            return false;
        }

        var inputTokens = input.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

        if (inputTokens.Length == 0 || inputTokens.Length > 256)
        {
            return false;
        }

        var matches = new List<(IReadOnlyDictionary<string, object?> Slots, int OptionalMatches)>();
        var exceededCandidateLimit = false;
        var searchSteps = 0;
        CollectMatches(
            parts,
            inputTokens,
            0,
            0,
            new Dictionary<string, object?>(StringComparer.Ordinal),
            0,
            matches,
            ref exceededCandidateLimit,
            ref searchSteps);

        if (exceededCandidateLimit || matches.Count == 0)
        {
            return false;
        }

        var maximumOptionalMatches = matches.Max(match => match.OptionalMatches);
        var bestMatches = matches
            .Where(match => match.OptionalMatches == maximumOptionalMatches)
            .ToArray();

        if (bestMatches.Length != 1)
        {
            return false;
        }

        matched = new MatchedToolIntent(definition, bestMatches[0].Slots);
        return true;
    }

    private static void CollectMatches(
        IReadOnlyList<ToolIntentPatternPart> parts,
        IReadOnlyList<string> inputTokens,
        int partIndex,
        int inputIndex,
        Dictionary<string, object?> slots,
        int optionalMatches,
        List<(IReadOnlyDictionary<string, object?> Slots, int OptionalMatches)> matches,
        ref bool exceededCandidateLimit,
        ref int searchSteps)
    {
        if (exceededCandidateLimit)
        {
            return;
        }

        searchSteps++;

        if (searchSteps > MaximumMatchSteps)
        {
            exceededCandidateLimit = true;
            return;
        }

        if (partIndex == parts.Count)
        {
            if (inputIndex == inputTokens.Count)
            {
                AddUniqueMatch(matches, slots, optionalMatches, ref exceededCandidateLimit);
            }

            return;
        }

        var part = parts[partIndex];

        if (part.IsOptional)
        {
            if (MatchesLiteralTokens(part.LiteralTokens, inputTokens, inputIndex))
            {
                CollectMatches(
                    parts,
                    inputTokens,
                    partIndex + 1,
                    inputIndex + part.LiteralTokens.Length,
                    slots,
                    optionalMatches + 1,
                    matches,
                    ref exceededCandidateLimit,
                    ref searchSteps);
            }

            CollectMatches(
                parts,
                inputTokens,
                partIndex + 1,
                inputIndex,
                slots,
                optionalMatches,
                matches,
                ref exceededCandidateLimit,
                ref searchSteps);
            return;
        }

        if (part.SlotName is null)
        {
            if (MatchesLiteralTokens(part.LiteralTokens, inputTokens, inputIndex))
            {
                CollectMatches(
                    parts,
                    inputTokens,
                    partIndex + 1,
                    inputIndex + part.LiteralTokens.Length,
                    slots,
                    optionalMatches,
                    matches,
                    ref exceededCandidateLimit,
                    ref searchSteps);
            }

            return;
        }

        if (part.SlotType == "text")
        {
            for (var length = 1;
                length <= inputTokens.Count - inputIndex && !exceededCandidateLimit;
                length++)
            {
                var captured = string.Join(
                    " ",
                    inputTokens.Skip(inputIndex).Take(length));

                if (inputIndex + length == inputTokens.Count)
                {
                    captured = captured.TrimEnd('.', '?', '!');
                }

                if (string.IsNullOrWhiteSpace(captured))
                {
                    continue;
                }

                slots[part.SlotName] = captured;
                CollectMatches(
                    parts,
                    inputTokens,
                    partIndex + 1,
                    inputIndex + length,
                    slots,
                    optionalMatches,
                    matches,
                    ref exceededCandidateLimit,
                    ref searchSteps);
                slots.Remove(part.SlotName);
            }

            return;
        }

        if (inputIndex >= inputTokens.Count ||
            !TryReadSlot(NormalizeToken(inputTokens[inputIndex]), part.SlotType!, out var value))
        {
            return;
        }

        slots[part.SlotName] = value;
        CollectMatches(
            parts,
            inputTokens,
            partIndex + 1,
            inputIndex + 1,
            slots,
            optionalMatches,
            matches,
            ref exceededCandidateLimit,
            ref searchSteps);
        slots.Remove(part.SlotName);
    }

    private static bool MatchesLiteralTokens(
        IReadOnlyList<string> expected,
        IReadOnlyList<string> actual,
        int inputIndex)
    {
        if (expected.Count > actual.Count - inputIndex)
        {
            return false;
        }

        for (var index = 0; index < expected.Count; index++)
        {
            var expectedToken = NormalizeToken(expected[index]);
            var actualToken = NormalizeToken(actual[inputIndex + index]);

            if (!string.Equals(expectedToken, actualToken, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    private static void AddUniqueMatch(
        List<(IReadOnlyDictionary<string, object?> Slots, int OptionalMatches)> matches,
        Dictionary<string, object?> slots,
        int optionalMatches,
        ref bool exceededCandidateLimit)
    {
        for (var index = 0; index < matches.Count; index++)
        {
            var existing = matches[index];

            if (existing.Slots.Count != slots.Count ||
                existing.Slots.Any(pair =>
                    !slots.TryGetValue(pair.Key, out var value) ||
                    !Equals(pair.Value, value)))
            {
                continue;
            }

            if (optionalMatches > existing.OptionalMatches)
            {
                matches[index] = (
                    new Dictionary<string, object?>(slots, StringComparer.Ordinal),
                    optionalMatches);
            }

            return;
        }

        if (matches.Count >= MaximumMatchCandidates)
        {
            exceededCandidateLimit = true;
            return;
        }

        matches.Add((
            new Dictionary<string, object?>(slots, StringComparer.Ordinal),
            optionalMatches));
    }

    private static bool TryReadSlot(
        string token,
        string type,
        out object? value)
    {
        value = null;

        switch (type)
        {
            case "number":
                if (!decimal.TryParse(
                    token,
                    NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture,
                    out var number))
                {
                    return false;
                }

                value = number;
                return true;

            case "word":
                if (!token.All(char.IsLetter))
                {
                    return false;
                }

                value = token;
                return true;

            case "text":
                value = token;
                return true;

            default:
                return false;
        }
    }

    private static string NormalizeToken(string token) =>
        token.TrimEnd(',', '.', '?', '!', ';', ':');
}
