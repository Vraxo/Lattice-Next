using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>Breaks one expression source into the tokens the expression parser consumes.</summary>
internal static class SemanticExpressionTokenizer
{
    internal static bool TryTokenize(
        string source,
        GenerationInputSyntax syntax,
        out ImmutableArray<Token> tokens)
    {
        tokens = ImmutableArray<Token>.Empty;
        if (syntax.ExpressionOperators.IsDefaultOrEmpty ||
            syntax.StringLiteralFormats.IsDefaultOrEmpty ||
            syntax.FunctionCallFormat is null)
        {
            return false;
        }

        var delimiters = InputSyntaxCallReader.GetDelimiters(syntax).ToArray();
        var operators = syntax.ExpressionOperators
            .OrderByDescending(format => format.Token.Length)
            .ToArray();
        var builder = ImmutableArray.CreateBuilder<Token>();
        var index = 0;

        while (index < source.Length)
        {
            if (char.IsWhiteSpace(source[index]))
            {
                index++;
                continue;
            }

            if (InputSyntaxLexicalReader.TryReadStringLiteral(
                    source, index, syntax, out var text, out var stringEnd))
            {
                builder.Add(new Token(TokenKind.Text, text));
                index = stringEnd;
                continue;
            }

            if (InputSyntaxNumberSyntax.TryReadUnsignedNumberAt(
                    source, index, syntax.NumberLiteralFormat, out var number, out var numberEnd))
            {
                builder.Add(new Token(TokenKind.Number, number));
                index = numberEnd;
                continue;
            }

            if (syntax.MemberAccessFormat is { } member && StartsWith(source, index, member.Separator))
            {
                builder.Add(new Token(TokenKind.MemberSeparator, member.Separator));
                index += member.Separator.Length;
                continue;
            }

            var wordOperator = operators.FirstOrDefault(format =>
                IsWordOperator(format.Token) &&
                StartsWith(source, index, format.Token) &&
                IsWordBoundary(source, index, format.Token.Length, syntax));
            if (wordOperator is not null)
            {
                builder.Add(new Token(TokenKind.Operator, wordOperator.Token));
                index += wordOperator.Token.Length;
                continue;
            }

            if (InputSyntaxLexicalReader.TryReadIdentifier(
                    source, index, syntax, out var identifier, out var identifierEnd))
            {
                builder.Add(new Token(TokenKind.Identifier, identifier));
                index = identifierEnd;
                continue;
            }

            var openingDelimiter = delimiters.FirstOrDefault(delimiter =>
                StartsWith(source, index, delimiter.OpeningDelimiter));
            if (openingDelimiter is not null)
            {
                builder.Add(new Token(
                    TokenKind.OpenDelimiter,
                    openingDelimiter.OpeningDelimiter,
                    MatchingDelimiter: openingDelimiter.ClosingDelimiter));
                index += openingDelimiter.OpeningDelimiter.Length;
                continue;
            }

            var closingDelimiter = delimiters.FirstOrDefault(delimiter =>
                StartsWith(source, index, delimiter.ClosingDelimiter));
            if (closingDelimiter is not null)
            {
                builder.Add(new Token(TokenKind.CloseDelimiter, closingDelimiter.ClosingDelimiter));
                index += closingDelimiter.ClosingDelimiter.Length;
                continue;
            }

            if (StartsWith(source, index, syntax.FunctionCallFormat.ArgumentSeparator))
            {
                builder.Add(new Token(TokenKind.ArgumentSeparator, syntax.FunctionCallFormat.ArgumentSeparator));
                index += syntax.FunctionCallFormat.ArgumentSeparator.Length;
                continue;
            }

            var symbolicOperator = operators.FirstOrDefault(format =>
                !IsWordOperator(format.Token) && StartsWith(source, index, format.Token));
            if (symbolicOperator is not null)
            {
                builder.Add(new Token(TokenKind.Operator, symbolicOperator.Token));
                index += symbolicOperator.Token.Length;
                continue;
            }

            return false;
        }

        if (builder.Count == 0 || builder.Count > SemanticExpressionLimits.MaximumTokens)
        {
            return false;
        }

        builder.Add(new Token(TokenKind.End, string.Empty));
        tokens = builder.ToImmutable();
        return true;
    }

    private static bool IsWordOperator(string token) =>
        token.Length > 0 && token.All(char.IsLetter);

    private static bool IsWordBoundary(
        string source,
        int index,
        int tokenLength,
        GenerationInputSyntax syntax)
    {
        var beforeIsIdentifier = index > 0 && syntax.IdentifierContinuationCharacters.Contains(source[index - 1]);
        var afterIndex = index + tokenLength;
        var afterIsIdentifier = afterIndex < source.Length &&
            syntax.IdentifierContinuationCharacters.Contains(source[afterIndex]);
        return !beforeIsIdentifier && !afterIsIdentifier;
    }

    private static bool StartsWith(string value, int index, string prefix) =>
        prefix.Length > 0 &&
        index >= 0 &&
        index + prefix.Length <= value.Length &&
        value.AsSpan(index, prefix.Length).SequenceEqual(prefix.AsSpan());
}
