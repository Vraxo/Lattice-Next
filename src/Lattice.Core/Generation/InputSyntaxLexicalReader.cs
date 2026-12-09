using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>Reads identifiers and string literals from source using one pack's input syntax.</summary>
internal static class InputSyntaxLexicalReader
{
    public static bool IsIdentifier(string value, GenerationInputSyntax? syntax)
    {
        if (string.IsNullOrEmpty(value) || syntax is null ||
            string.IsNullOrEmpty(syntax.IdentifierStartCharacters) ||
            string.IsNullOrEmpty(syntax.IdentifierContinuationCharacters) ||
            !syntax.IdentifierStartCharacters.Contains(value[0]))
        {
            return false;
        }

        for (var index = 1; index < value.Length; index++)
        {
            if (!syntax.IdentifierContinuationCharacters.Contains(value[index]))
            {
                return false;
            }
        }

        return true;
    }

    public static bool IsStringLiteral(string value, GenerationInputSyntax? syntax)
    {
        if (syntax is null || syntax.StringLiteralFormats.IsDefaultOrEmpty)
        {
            return false;
        }

        return TryReadStringLiteral(value, 0, syntax, out _, out var end) && end == value.Length;
    }

    internal static bool TryReadStringLiteral(
        string source,
        int start,
        GenerationInputSyntax? syntax,
        out string value,
        out int end)
    {
        value = string.Empty;
        end = start;
        if (syntax is null || syntax.StringLiteralFormats.IsDefaultOrEmpty)
        {
            return false;
        }

        foreach (var format in syntax.StringLiteralFormats
                     .OrderByDescending(format => format.OpeningDelimiter.Length))
        {
            if (!SourceCursor.StartsWith(source, start, format.OpeningDelimiter))
            {
                continue;
            }

            if (!TryReadStringLiteralAt(source, start, format, out end))
            {
                return false;
            }

            var contentStart = start + format.OpeningDelimiter.Length;
            var contentEnd = end - format.ClosingDelimiter.Length;
            var builder = new System.Text.StringBuilder(contentEnd - contentStart);
            var index = contentStart;
            while (index < contentEnd)
            {
                if (SourceCursor.StartsWith(source, index, format.EscapePrefix))
                {
                    var escape = format.EscapeSequences
                        .OrderByDescending(sequence => sequence.Sequence.Length)
                        .FirstOrDefault(sequence => SourceCursor.StartsWith(source, index, sequence.Sequence));
                    if (escape is not null)
                    {
                        builder.Append(escape.Value);
                        index += escape.Sequence.Length;
                        continue;
                    }

                    if (!format.AllowUnknownEscapes ||
                        index + format.EscapePrefix.Length >= contentEnd)
                    {
                        return false;
                    }

                    builder.Append(format.EscapePrefix);
                    index += format.EscapePrefix.Length;
                    builder.Append(source[index++]);
                    continue;
                }

                builder.Append(source[index++]);
            }

            value = builder.ToString();
            return true;
        }

        return false;
    }

    internal static bool TryReadIdentifier(
        string source,
        int start,
        GenerationInputSyntax syntax,
        out string identifier,
        out int end)
    {
        identifier = string.Empty;
        end = start;
        if (start >= source.Length || !syntax.IdentifierStartCharacters.Contains(source[start]))
        {
            return false;
        }

        end++;
        while (end < source.Length && syntax.IdentifierContinuationCharacters.Contains(source[end]))
        {
            end++;
        }

        identifier = source[start..end];
        return true;
    }

    internal static bool TryReadStringAt(
        string source,
        int start,
        ImmutableArray<GenerationInputStringLiteralFormat> formats,
        out int end,
        out bool invalid)
    {
        end = start;
        invalid = false;
        if (formats.IsDefaultOrEmpty)
        {
            return false;
        }

        foreach (var format in formats.OrderByDescending(format => format.OpeningDelimiter.Length))
        {
            if (!SourceCursor.StartsWith(source, start, format.OpeningDelimiter))
            {
                continue;
            }

            if (!TryReadStringLiteralAt(source, start, format, out end))
            {
                invalid = true;
            }

            return end > start;
        }

        return false;
    }

    private static bool TryReadStringLiteralAt(
        string source,
        int start,
        GenerationInputStringLiteralFormat format,
        out int end)
    {
        end = start;
        if (string.IsNullOrEmpty(format.OpeningDelimiter) ||
            string.IsNullOrEmpty(format.ClosingDelimiter) ||
            string.IsNullOrEmpty(format.EscapePrefix) ||
            format.EscapeSequences.IsDefault ||
            !SourceCursor.StartsWith(source, start, format.OpeningDelimiter))
        {
            return false;
        }

        var index = start + format.OpeningDelimiter.Length;
        var escapes = format.EscapeSequences
            .OrderByDescending(sequence => sequence.Sequence.Length)
            .ToArray();
        while (index < source.Length)
        {
            if (SourceCursor.StartsWith(source, index, format.EscapePrefix))
            {
                var escape = escapes.FirstOrDefault(sequence => SourceCursor.StartsWith(source, index, sequence.Sequence));
                if (escape is not null)
                {
                    index += escape.Sequence.Length;
                    continue;
                }

                if (!format.AllowUnknownEscapes ||
                    index + format.EscapePrefix.Length >= source.Length)
                {
                    return false;
                }

                index += format.EscapePrefix.Length + 1;
                continue;
            }

            var character = source[index];
            if (!format.AllowUnescapedLineBreaks && character is '\r' or '\n')
            {
                return false;
            }

            if (SourceCursor.StartsWith(source, index, format.ClosingDelimiter))
            {
                end = index + format.ClosingDelimiter.Length;
                return true;
            }

            index++;
        }

        return false;
    }
}
