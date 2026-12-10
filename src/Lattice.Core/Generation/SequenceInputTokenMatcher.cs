using System.Collections.Immutable;
using Lattice.Core.Language;

namespace Lattice.Core.Generation;

internal static class SequenceInputTokenMatcher
{
    public static List<int> FindRuleMatches(
        ImmutableArray<EnglishToken> tokens,
        SequenceInputFactRule rule)
    {
        var matchPositions = new List<int>();
        var searchStart = 0;
        while (TryFindMatch(tokens, rule.MatchTokens, searchStart, out var matchedToken, rule.SearchAllSentences))
        {
            if (!rule.FollowingMatchTokens.IsDefaultOrEmpty &&
                !MatchesClauseLookahead(tokens, matchedToken + 1, rule.FollowingMatchTokens))
            {
                searchStart = matchedToken + 1;
                continue;
            }

            if (!rule.ForbiddenFollowingMatchTokens.IsDefaultOrEmpty &&
                MatchesClauseLookahead(tokens, matchedToken + 1, rule.ForbiddenFollowingMatchTokens))
            {
                searchStart = matchedToken + 1;
                continue;
            }

            matchPositions.Add(matchedToken);
            if (!rule.RepeatMatches)
            {
                break;
            }

            searchStart = matchedToken + 1;
        }

        if (matchPositions.Count == 0)
        {
            return matchPositions;
        }

        var matchesRequiredSequence = rule.RequiredAnySequences.IsDefaultOrEmpty ||
            rule.RequiredAnySequences.Any(sequence =>
                TryFindMatch(tokens, sequence, 0, out _, searchAllSentences: true));
        var matchesAllRequiredSequences = rule.RequiredAllSequences.IsDefaultOrEmpty ||
            rule.RequiredAllSequences.All(sequence =>
                TryFindMatch(tokens, sequence, 0, out _, searchAllSentences: true));
        var matchesForbiddenSequence = !rule.ForbiddenAnySequences.IsDefaultOrEmpty &&
            rule.ForbiddenAnySequences.Any(sequence =>
                TryFindMatch(tokens, sequence, 0, out _, searchAllSentences: true));

        if (!matchesRequiredSequence || !matchesAllRequiredSequences || matchesForbiddenSequence)
        {
            matchPositions.Clear();
        }

        return matchPositions;
    }

    private static bool MatchesClauseLookahead(
        ImmutableArray<EnglishToken> tokens,
        int start,
        ImmutableArray<string> pattern)
    {
        var matched = 0;
        for (var index = start; index < tokens.Length; index++)
        {
            var token = tokens[index];
            if (token.IsQuoted)
            {
                continue;
            }

            if (token.Value.Equals("then", StringComparison.OrdinalIgnoreCase) ||
                (token.IsPunctuation && token.Value is "." or "?" or "!"))
            {
                return false;
            }

            if (token.Value.Equals(pattern[matched], StringComparison.OrdinalIgnoreCase) &&
                ++matched == pattern.Length)
            {
                return true;
            }
        }

        return false;
    }

    internal static bool TryFindMatch(
        ImmutableArray<EnglishToken> tokens,
        ImmutableArray<string> pattern,
        int startIndex,
        out int lastMatchedToken,
        bool searchAllSentences = false,
        bool ignoreEmbeddedDecimalPoints = false)
    {
        lastMatchedToken = -1;
        var patternIndex = 0;

        for (var tokenIndex = startIndex; tokenIndex < tokens.Length; tokenIndex++)
        {
            var token = tokens[tokenIndex];
            var isEmbeddedDecimalPoint = token.Value == "." &&
                tokenIndex > 0 &&
                tokenIndex + 1 < tokens.Length &&
                tokens[tokenIndex - 1].Value.Length > 0 &&
                tokens[tokenIndex + 1].Value.Length > 0 &&
                tokens[tokenIndex - 1].Value.All(char.IsAsciiDigit) &&
                tokens[tokenIndex + 1].Value.All(char.IsAsciiDigit);
            if (token.IsPunctuation &&
                token.Value is "." or "?" or "!" &&
                (!ignoreEmbeddedDecimalPoints || !isEmbeddedDecimalPoint) &&
                !token.Value.Equals(pattern[patternIndex], StringComparison.OrdinalIgnoreCase))
            {
                if (!searchAllSentences)
                {
                    break;
                }

                patternIndex = 0;
                continue;
            }

            if (token.IsQuoted ||
                (token.IsPunctuation &&
                 !token.Value.Equals(pattern[patternIndex], StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            if (!token.Value.Equals(pattern[patternIndex], StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            lastMatchedToken = tokenIndex;
            patternIndex++;
            if (patternIndex == pattern.Length)
            {
                return true;
            }
        }

        lastMatchedToken = -1;
        return false;
    }
}
