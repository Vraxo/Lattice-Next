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

    public static bool TryCaptureValue(
        string input,
        ImmutableArray<EnglishToken> tokens,
        int lastMatchedToken,
        ImmutableArray<string> startAfterTokens,
        ImmutableArray<ImmutableArray<string>> startAfterSequences,
        ImmutableArray<string> stopBeforeTokens,
        ImmutableArray<ImmutableArray<string>> stopBeforeSequences,
        ImmutableArray<string> trimPrefixTokens,
        string trimSuffixCharacters,
        bool preserveRawValue,
        out string value)
    {
        value = string.Empty;
        if (lastMatchedToken < 0 || lastMatchedToken >= tokens.Length)
        {
            return false;
        }

        var startToken = lastMatchedToken;
        if (!startAfterTokens.IsDefaultOrEmpty)
        {
            if (!TryFindMatch(tokens, startAfterTokens, lastMatchedToken + 1, out startToken, ignoreEmbeddedDecimalPoints: true))
            {
                return false;
            }
        }
        else if (!startAfterSequences.IsDefaultOrEmpty)
        {
            var matchedStart = int.MaxValue;
            foreach (var sequence in startAfterSequences)
            {
                if (TryFindMatch(tokens, sequence, lastMatchedToken + 1, out var candidateStart, ignoreEmbeddedDecimalPoints: true) &&
                    candidateStart < matchedStart)
                {
                    matchedStart = candidateStart;
                }
            }

            if (matchedStart == int.MaxValue)
            {
                return false;
            }

            startToken = matchedStart;
        }

        var captureStart = tokens[startToken].Start + tokens[startToken].Length;
        if (captureStart >= input.Length)
        {
            return false;
        }

        var captureEnd = input.Length;
        for (var index = startToken + 1; index < tokens.Length; index++)
        {
            var token = tokens[index];
            if (!token.IsQuoted &&
                token.IsPunctuation &&
                token.Value is "." or "?" or "!" &&
                !IsEmbeddedPeriod(input, token))
            {
                captureEnd = token.Value == "!"
                    ? token.Start + token.Length
                    : token.Start;
                break;
            }

            if (!token.IsQuoted &&
                ((!stopBeforeTokens.IsDefaultOrEmpty &&
                  stopBeforeTokens.Any(stop =>
                      token.Value.Equals(stop, StringComparison.OrdinalIgnoreCase))) ||
                 (!stopBeforeSequences.IsDefaultOrEmpty &&
                  stopBeforeSequences.Any(sequence =>
                      MatchesSequenceAt(tokens, index, sequence)))))
            {
                captureEnd = token.Start;
                break;
            }
        }

        var capturedText = input[captureStart..captureEnd].Trim();
        var quotedValue = tokens
            .Skip(startToken + 1)
            .TakeWhile(token => token.Start < captureEnd)
            .FirstOrDefault(token => token.IsQuoted);
        if (preserveRawValue)
        {
            value = capturedText;
        }
        else if (quotedValue.IsQuoted)
        {
            value = quotedValue.Value;
        }
        else
        {
            value = capturedText;
            if (value.EndsWith(".", StringComparison.Ordinal) ||
                value.EndsWith("?", StringComparison.Ordinal))
            {
                value = value[..^1].TrimEnd();
            }
        }

        if (!trimPrefixTokens.IsDefaultOrEmpty)
        {
            var prefixEnd = value.IndexOfAny([' ', '\t', '\r', '\n']);
            var firstToken = prefixEnd < 0 ? value : value[..prefixEnd];
            if (trimPrefixTokens.Contains(firstToken, StringComparer.OrdinalIgnoreCase))
            {
                value = prefixEnd < 0 ? string.Empty : value[(prefixEnd + 1)..].TrimStart();
            }
        }

        if (trimSuffixCharacters.Length > 0)
        {
            value = value.TrimEnd().TrimEnd(trimSuffixCharacters.ToCharArray()).TrimEnd();
        }

        return value.Length > 0;
    }

    public static int FindSentenceEnd(string input, ImmutableArray<EnglishToken> tokens, int position)
    {
        for (var index = position + 1; index < tokens.Length; index++)
        {
            var token = tokens[index];
            if (!token.IsQuoted && token.IsPunctuation && token.Value is "." or "?" or "!" &&
                !IsEmbeddedPeriod(input, token))
            {
                return index;
            }
        }

        return tokens.Length;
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

    private static bool TryFindMatch(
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

    private static bool IsEmbeddedPeriod(string input, EnglishToken token) =>
        token.Value == "." &&
        token.Start > 0 &&
        token.Start + token.Length < input.Length &&
        !char.IsWhiteSpace(input[token.Start - 1]) &&
        (char.IsLetterOrDigit(input[token.Start + token.Length]) || input[token.Start + token.Length] == '_');

    private static bool MatchesSequenceAt(
        ImmutableArray<EnglishToken> tokens,
        int startIndex,
        ImmutableArray<string> sequence)
    {
        if (sequence.IsDefaultOrEmpty)
        {
            return false;
        }

        var patternIndex = 0;
        for (var index = startIndex; index < tokens.Length && patternIndex < sequence.Length; index++)
        {
            if (tokens[index].IsPunctuation || tokens[index].IsQuoted ||
                !tokens[index].Value.Equals(sequence[patternIndex], StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            patternIndex++;
        }

        return patternIndex == sequence.Length;
    }
}
