using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>Reads a function call and its arguments from source using one pack's input syntax.</summary>
internal static class InputSyntaxCallReader
{
    public static bool TryParseFunctionCall(
        string source,
        GenerationInputSyntax? syntax,
        out string functionName,
        out ImmutableArray<string> arguments)
    {
        functionName = string.Empty;
        arguments = ImmutableArray<string>.Empty;
        if (string.IsNullOrWhiteSpace(source) ||
            syntax is null ||
            syntax.FunctionCallFormat is not { } format)
        {
            return false;
        }

        var index = SourceCursor.SkipWhitespace(source, 0);
        if (!InputSyntaxLexicalReader.TryReadIdentifier(source, index, syntax, out functionName, out index))
        {
            return false;
        }

        index = SourceCursor.SkipWhitespace(source, index);
        if (!SourceCursor.StartsWith(source, index, format.OpeningDelimiter))
        {
            return false;
        }

        index += format.OpeningDelimiter.Length;
        if (!TryReadArguments(source, index, format, syntax, out arguments, out index))
        {
            return false;
        }

        return SourceCursor.SkipWhitespace(source, index) == source.Length;
    }

    internal static ImmutableArray<GenerationDelimiterPair> GetDelimiters(
        GenerationInputSyntax syntax,
        GenerationFunctionCallFormat? functionCallFormat = null)
    {
        var delimiters = syntax.GroupingDelimiters.IsDefault
            ? ImmutableArray<GenerationDelimiterPair>.Empty
            : syntax.GroupingDelimiters;
        if (syntax.ExpressionGroupingDelimiter is { } expressionGrouping &&
            !delimiters.Contains(expressionGrouping))
        {
            delimiters = delimiters.Add(expressionGrouping);
        }

        if (syntax.SubscriptDelimiter is { } subscript && !delimiters.Contains(subscript))
        {
            delimiters = delimiters.Add(subscript);
        }

        if (syntax.ListLiteralDelimiter is { } list && !delimiters.Contains(list))
        {
            delimiters = delimiters.Add(list);
        }

        var callFormat = functionCallFormat ?? syntax.FunctionCallFormat;
        if (callFormat is not null)
        {
            var functionCallDelimiter = new GenerationDelimiterPair(
                callFormat.OpeningDelimiter,
                callFormat.ClosingDelimiter);
            if (!delimiters.Contains(functionCallDelimiter))
            {
                delimiters = delimiters.Add(functionCallDelimiter);
            }
        }

        return delimiters
            .OrderByDescending(delimiter => delimiter.OpeningDelimiter.Length)
            .ToImmutableArray();
    }

    private static bool TryReadArguments(
        string source,
        int start,
        GenerationFunctionCallFormat format,
        GenerationInputSyntax syntax,
        out ImmutableArray<string> arguments,
        out int end)
    {
        arguments = ImmutableArray<string>.Empty;
        end = start;
        var items = ImmutableArray.CreateBuilder<string>();
        var argumentStart = start;
        var hasSeparator = false;
        var index = start;
        var delimiters = GetDelimiters(syntax, format).ToArray();
        var closingDelimiters = delimiters
            .Select(delimiter => delimiter.ClosingDelimiter)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var expectedClosings = new Stack<string>();

        while (index < source.Length)
        {
            if (InputSyntaxLexicalReader.TryReadStringAt(source, index, syntax.StringLiteralFormats, out var stringEnd, out var invalidString))
            {
                index = stringEnd;
                continue;
            }

            if (invalidString)
            {
                return false;
            }

            var opening = delimiters.FirstOrDefault(delimiter =>
                SourceCursor.StartsWith(source, index, delimiter.OpeningDelimiter));
            if (opening is not null)
            {
                expectedClosings.Push(opening.ClosingDelimiter);
                index += opening.OpeningDelimiter.Length;
                continue;
            }

            if (expectedClosings.TryPeek(out var expectedClosing))
            {
                if (SourceCursor.StartsWith(source, index, expectedClosing))
                {
                    expectedClosings.Pop();
                    index += expectedClosing.Length;
                    continue;
                }

                if (closingDelimiters.Any(delimiter => SourceCursor.StartsWith(source, index, delimiter)))
                {
                    return false;
                }
            }
            else if (SourceCursor.StartsWith(source, index, format.ClosingDelimiter))
            {
                var finalArgument = source[argumentStart..index].Trim();
                if (finalArgument.Length > 0)
                {
                    items.Add(finalArgument);
                }
                else if (hasSeparator)
                {
                    return false;
                }

                arguments = items.ToImmutable();
                end = index + format.ClosingDelimiter.Length;
                return true;
            }
            else if (closingDelimiters.Any(delimiter => SourceCursor.StartsWith(source, index, delimiter)))
            {
                return false;
            }

            if (expectedClosings.Count == 0 && SourceCursor.StartsWith(source, index, format.ArgumentSeparator))
            {
                var argument = source[argumentStart..index].Trim();
                if (argument.Length == 0)
                {
                    return false;
                }

                items.Add(argument);
                index += format.ArgumentSeparator.Length;
                argumentStart = index;
                hasSeparator = true;
                continue;
            }

            index++;
        }

        return false;
    }
}
