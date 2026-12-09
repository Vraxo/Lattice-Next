using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>Reads, normalizes, and spells the number literals one pack's input syntax allows.</summary>
internal static class InputSyntaxNumberSyntax
{
    public static bool IsNumberLiteral(string value, GenerationInputSyntax? syntax)
    {
        if (string.IsNullOrWhiteSpace(value) ||
            syntax?.NumberLiteralFormat is not { } format ||
            string.IsNullOrEmpty(format.Digits) ||
            string.IsNullOrEmpty(format.DecimalSeparator) ||
            string.IsNullOrEmpty(format.PositiveSign) ||
            string.IsNullOrEmpty(format.NegativeSign))
        {
            return false;
        }

        var index = 0;
        if (SourceCursor.StartsWith(value, index, format.PositiveSign) || SourceCursor.StartsWith(value, index, format.NegativeSign))
        {
            index += SourceCursor.StartsWith(value, index, format.PositiveSign)
                ? format.PositiveSign.Length
                : format.NegativeSign.Length;
        }

        return TryReadUnsignedNumberAt(value, index, format, out _, out var end) &&
            end == value.Length;
    }

    internal static bool TryReadUnsignedNumberAt(
        string source,
        int start,
        GenerationNumberLiteralFormat format,
        out string literal,
        out int end)
    {
        literal = string.Empty;
        end = start;
        if (start < 0 || start >= source.Length ||
            string.IsNullOrEmpty(format.Digits) ||
            string.IsNullOrEmpty(format.DecimalSeparator))
        {
            return false;
        }

        var index = start;
        if (SourceCursor.ConsumeDigits(source, ref index, format.Digits) == 0)
        {
            return false;
        }

        if (SourceCursor.StartsWith(source, index, format.DecimalSeparator))
        {
            var decimalEnd = index + format.DecimalSeparator.Length;
            var fractionalDigitCount = SourceCursor.ConsumeDigits(source, ref decimalEnd, format.Digits);
            if (fractionalDigitCount > 0)
            {
                index = decimalEnd;
            }
        }

        literal = source[start..index];
        end = index;
        return true;
    }

    internal static bool TryNormalizeNumberLiteral(
        string literal,
        GenerationNumberLiteralFormat format,
        out string canonical)
    {
        canonical = string.Empty;
        if (format.Digits.Length != 10 ||
            !TryReadUnsignedNumberAt(literal, 0, format, out _, out var end) ||
            end != literal.Length)
        {
            return false;
        }

        var builder = new System.Text.StringBuilder(literal.Length);
        var index = 0;
        while (index < literal.Length)
        {
            if (SourceCursor.StartsWith(literal, index, format.DecimalSeparator))
            {
                builder.Append('.');
                index += format.DecimalSeparator.Length;
                continue;
            }

            var digit = format.Digits.IndexOf(literal[index]);
            if (digit < 0)
            {
                return false;
            }

            builder.Append((char)('0' + digit));
            index++;
        }

        canonical = builder.ToString();
        return true;
    }

    internal static bool TryFormatNumberLiteral(
        string canonical,
        GenerationNumberLiteralFormat format,
        out string literal)
    {
        literal = string.Empty;
        if (format.Digits.Length != 10 ||
            !SemanticExpressionAnalysis.IsValid(new SemanticNumberExpression(canonical)))
        {
            return false;
        }

        var builder = new System.Text.StringBuilder(canonical.Length);
        foreach (var character in canonical)
        {
            if (character == '.')
            {
                builder.Append(format.DecimalSeparator);
            }
            else
            {
                builder.Append(format.Digits[character - '0']);
            }
        }

        literal = builder.ToString();
        return true;
    }
}
