using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>Checks the shape of the format strings and delimiter pairs a pack declares.</summary>
internal static class LanguagePackFormatRules
{
    internal static bool IsValidApiExpressionFormats(ImmutableArray<GenerationApiExpressionFormat> formats)
    {
        if (formats.IsDefault)
        {
            return false;
        }

        if (formats.Length > 64)
        {
            return false;
        }

        var contracts = new HashSet<string>(StringComparer.Ordinal);
        return formats.All(format =>
            format is not null &&
            LanguagePackIdentifierRules.IsIdentifier(format.Contract) &&
            !string.IsNullOrWhiteSpace(format.Format) &&
            format.Format.Length <= 128 &&
            IsValidApiArguments(format) &&
            contracts.Add(format.Contract));
    }

    internal static bool IsValidApiArguments(GenerationApiExpressionFormat format)
    {
        if (format.ArgumentCount is < 0 or > 8)
        {
            return false;
        }

        var remaining = format.Format;
        for (var index = 0; index < format.ArgumentCount; index++)
        {
            var placeholder = "{" + index + "}";
            if (!remaining.Contains(placeholder, StringComparison.Ordinal))
            {
                return false;
            }

            remaining = remaining.Replace(placeholder, string.Empty, StringComparison.Ordinal);
        }

        return !remaining.Contains('{') && !remaining.Contains('}');
    }

    internal static bool IsValidRecordLiteralFormat(GenerationRecordLiteralFormat format) =>
        !string.IsNullOrWhiteSpace(format.OpeningDelimiter) &&
        format.OpeningDelimiter.Length <= 32 &&
        !string.IsNullOrWhiteSpace(format.ClosingDelimiter) &&
        format.ClosingDelimiter.Length <= 32 &&
        !string.IsNullOrWhiteSpace(format.EntrySeparator) &&
        format.EntrySeparator.Length <= 32 &&
        format.EntryFormat is not null &&
        format.EntryFormat.Length <= 64 &&
        format.EntryFormat.Contains("{0}", StringComparison.Ordinal) &&
        format.EntryFormat.Contains("{1}", StringComparison.Ordinal) &&
        IsValidExpressionFormat(format.TextFormat, 32, "{0}");

    internal static bool IsValidExpressionFormat(string? format, int maximumLength, params string[] placeholders) =>
        format is null ||
        (format.Length > 0 &&
         format.Length <= maximumLength &&
         placeholders.All(placeholder => format.Contains(placeholder, StringComparison.Ordinal)));

    internal static bool IsValidInterpolationFormat(GenerationInterpolationFormat format) =>
        format is not null &&
        !string.IsNullOrEmpty(format.Opening) &&
        format.Opening.Length <= 8 &&
        !string.IsNullOrEmpty(format.PlaceholderOpening) &&
        format.PlaceholderOpening.Length <= 4 &&
        !string.IsNullOrEmpty(format.PlaceholderClosing) &&
        format.PlaceholderClosing.Length <= 4 &&
        !string.IsNullOrEmpty(format.Closing) &&
        format.Closing.Length <= 8;

    internal static bool IsValidConversionFormats(ImmutableArray<GenerationConversionFormat> formats) =>
        formats.Length <= 8 &&
        formats.All(format =>
            format is not null &&
            Enum.TryParse<SemanticValueKind>(format.Target, ignoreCase: false, out var target) &&
            Enum.IsDefined(target) &&
            target is SemanticValueKind.Number or SemanticValueKind.Text &&
            !string.IsNullOrEmpty(format.Format) &&
            format.Format.Length <= 64 &&
            format.Format.Contains("{0}", StringComparison.Ordinal)) &&
        formats
            .Select(format => format.Target)
            .Distinct(StringComparer.Ordinal)
            .Count() == formats.Length;

    internal static bool IsValidMemberAccessFormat(
        GenerationMemberAccessFormat format,
        GenerationInputSyntax syntax) =>
        !string.IsNullOrEmpty(format.Separator) &&
        format.Separator.Length <= 4 &&
        !format.Separator.Any(char.IsWhiteSpace) &&
        !format.Separator.Any(character =>
            syntax.IdentifierStartCharacters.Contains(character) ||
            syntax.IdentifierContinuationCharacters.Contains(character));

    internal static bool IsValidExpressionGroupingDelimiter(GenerationDelimiterPair? delimiter) =>
        delimiter is not null &&
        !string.IsNullOrEmpty(delimiter.OpeningDelimiter) &&
        delimiter.OpeningDelimiter.Length <= 16 &&
        !string.IsNullOrEmpty(delimiter.ClosingDelimiter) &&
        delimiter.ClosingDelimiter.Length <= 16 &&
        delimiter.OpeningDelimiter != delimiter.ClosingDelimiter;

    internal static bool IsValidBooleanLiteralFormat(
        GenerationBooleanLiteralFormat format,
        GenerationInputSyntax syntax) =>
        !string.IsNullOrWhiteSpace(format.TrueLiteral) &&
        format.TrueLiteral.Length <= 32 &&
        InputSyntaxLexicalReader.IsIdentifier(format.TrueLiteral, syntax) &&
        !string.IsNullOrWhiteSpace(format.FalseLiteral) &&
        format.FalseLiteral.Length <= 32 &&
        InputSyntaxLexicalReader.IsIdentifier(format.FalseLiteral, syntax) &&
        !string.Equals(format.TrueLiteral, format.FalseLiteral, StringComparison.Ordinal);

    internal static bool IsValidNumberLiteralFormat(GenerationNumberLiteralFormat format)
    {
        return format is not null &&
            !string.IsNullOrEmpty(format.Digits) &&
            format.Digits.Length == 10 &&
            format.Digits.Distinct().Count() == format.Digits.Length &&
            !format.Digits.Any(char.IsWhiteSpace) &&
            !string.IsNullOrEmpty(format.DecimalSeparator) &&
            format.DecimalSeparator.Length <= 8 &&
            !string.IsNullOrEmpty(format.PositiveSign) &&
            format.PositiveSign.Length <= 4 &&
            !string.IsNullOrEmpty(format.NegativeSign) &&
            format.NegativeSign.Length <= 4 &&
            format.PositiveSign != format.NegativeSign &&
            !format.Digits.Contains(format.DecimalSeparator, StringComparison.Ordinal) &&
            !format.Digits.Contains(format.PositiveSign, StringComparison.Ordinal) &&
            !format.Digits.Contains(format.NegativeSign, StringComparison.Ordinal) &&
            !format.DecimalSeparator.Contains(format.PositiveSign, StringComparison.Ordinal) &&
            !format.DecimalSeparator.Contains(format.NegativeSign, StringComparison.Ordinal);
    }

    internal static bool IsValidFunctionCallFormat(GenerationFunctionCallFormat format) =>
        format is not null &&
        !string.IsNullOrEmpty(format.OpeningDelimiter) && format.OpeningDelimiter.Length <= 16 &&
        !string.IsNullOrEmpty(format.ClosingDelimiter) && format.ClosingDelimiter.Length <= 16 &&
        !string.IsNullOrEmpty(format.ArgumentSeparator) && format.ArgumentSeparator.Length <= 16 &&
        (format.RenderingArgumentSeparator is null ||
         format.RenderingArgumentSeparator.Length is > 0 and <= 16) &&
        format.OpeningDelimiter != format.ClosingDelimiter &&
        format.OpeningDelimiter != format.ArgumentSeparator &&
        format.ClosingDelimiter != format.ArgumentSeparator;
}
