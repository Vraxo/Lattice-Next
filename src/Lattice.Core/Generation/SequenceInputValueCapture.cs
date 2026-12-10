using System.Collections.Immutable;
using Lattice.Core.Language;

namespace Lattice.Core.Generation;

internal static class SequenceInputValueCapture
{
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
            if (!SequenceInputTokenMatcher.TryFindMatch(tokens, startAfterTokens, lastMatchedToken + 1, out startToken, ignoreEmbeddedDecimalPoints: true))
            {
                return false;
            }
        }
        else if (!startAfterSequences.IsDefaultOrEmpty)
        {
            var matchedStart = int.MaxValue;
            foreach (var sequence in startAfterSequences)
            {
                if (SequenceInputTokenMatcher.TryFindMatch(tokens, sequence, lastMatchedToken + 1, out var candidateStart, ignoreEmbeddedDecimalPoints: true) &&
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
