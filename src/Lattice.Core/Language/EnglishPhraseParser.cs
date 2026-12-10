using System.Collections.Immutable;

namespace Lattice.Core.Language;

internal static class EnglishPhraseParser
{
    private static readonly HashSet<string> Prepositions = new(StringComparer.OrdinalIgnoreCase)
    {
        "about", "as", "at", "by", "for", "from", "in", "into", "of", "on",
        "through", "to", "using", "with", "without"
    };

    internal static bool IsPreposition(string value) => Prepositions.Contains(value);

    internal static int FindNextPreposition(
        ImmutableArray<EnglishToken> tokens,
        int start,
        int end)
    {
        for (var index = start; index < end; index++)
        {
            if (Prepositions.Contains(tokens[index].Value))
            {
                return index;
            }
        }

        return -1;
    }

    internal static ImmutableArray<EnglishPrepositionalPhrase> ParsePrepositionalPhrases(
        string source,
        ImmutableArray<EnglishToken> tokens,
        int firstPreposition,
        int end)
    {
        if (firstPreposition < 0)
        {
            return ImmutableArray<EnglishPrepositionalPhrase>.Empty;
        }

        var phrases = ImmutableArray.CreateBuilder<EnglishPrepositionalPhrase>();
        var index = firstPreposition;

        while (index < end)
        {
            if (!Prepositions.Contains(tokens[index].Value))
            {
                index++;
                continue;
            }

            var objectStart = index + 1;
            var nextPreposition = FindNextPreposition(tokens, objectStart, end);
            var objectEnd = nextPreposition >= 0 ? nextPreposition : end;
            var objectPhrase = TryCreateNounPhrase(source, tokens, objectStart, objectEnd);

            if (objectPhrase is not null)
            {
                phrases.Add(new EnglishPrepositionalPhrase(
                    tokens[index].Value.ToLowerInvariant(),
                    objectPhrase,
                    index,
                    objectEnd));
            }

            index = objectEnd;
        }

        return phrases.ToImmutable();
    }

    internal static EnglishNounPhrase? TryCreateNounPhrase(
        string source,
        ImmutableArray<EnglishToken> tokens,
        int start,
        int end)
    {
        if (start >= end)
        {
            return null;
        }

        var determiner = tokens[start].Value.ToLowerInvariant() is "a" or "an" or "the"
            ? tokens[start].Value.ToLowerInvariant()
            : null;
        var headToken = tokens[end - 1];
        var modifiers = tokens
            .Skip(start)
            .Take(end - start - 1)
            .Where((_, index) => !(index == 0 && determiner is not null))
            .Select(token => token.Value)
            .ToImmutableArray();

        var text = start + 1 == end && headToken.IsQuoted
            ? headToken.Value
            : source[tokens[start].Start..(headToken.Start + headToken.Length)].Trim();

        return new EnglishNounPhrase(
            text,
            headToken.Value,
            determiner,
            modifiers,
            start,
            end - 1);
    }
}
