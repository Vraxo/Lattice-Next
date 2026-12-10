using System.Collections.Immutable;

namespace Lattice.Core.Language;

internal static class EnglishVerbRecognizer
{
    private static readonly HashSet<string> AdditionalVerbs = new(StringComparer.OrdinalIgnoreCase)
    {
        "create", "define", "generate", "build", "write", "print", "display", "show", "output", "say",
        "explain", "recommend", "plan", "learn", "start", "operate", "set", "accept", "report"
    };
    internal static List<int> FindVerbIndexes(ImmutableArray<EnglishToken> tokens)
    {
        var indexes = new List<int>();

        for (var index = 0; index < tokens.Length; index++)
        {
            if (TryGetBaseVerb(tokens[index].Value, out _))
            {
                indexes.Add(index);
            }
        }

        return indexes;
    }

    private static bool TryGetBaseVerb(string value, out string baseVerb)
    {
        if (EnglishPhraseParser.IsPreposition(value))
        {
            baseVerb = string.Empty;
            return false;
        }

        foreach (var candidate in AdditionalVerbs)
        {
            if (MatchesVerbForm(value, candidate))
            {
                baseVerb = candidate;
                return true;
            }
        }

        foreach (var candidate in EnglishLexicon.BaseRelationVerbs)
        {
            if (MatchesVerbForm(value, candidate))
            {
                baseVerb = candidate;
                return true;
            }
        }

        baseVerb = string.Empty;
        return false;
    }

    private static bool MatchesVerbForm(string value, string baseVerb)
    {
        if (value.Equals(baseVerb, StringComparison.OrdinalIgnoreCase) ||
            value.Equals(EnglishMorphology.InflectThirdPersonSingular(baseVerb), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var gerund = baseVerb.EndsWith("e", StringComparison.OrdinalIgnoreCase)
            ? $"{baseVerb[..^1]}ing"
            : $"{baseVerb}ing";

        return value.Equals(gerund, StringComparison.OrdinalIgnoreCase);
    }

    internal static string GetBaseVerb(string value) =>
        TryGetBaseVerb(value, out var baseVerb) ? baseVerb : value.ToLowerInvariant();
}
