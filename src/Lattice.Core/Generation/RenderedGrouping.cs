namespace Lattice.Core.Generation;

/// <summary>Wraps an already rendered expression in the pack's grouping delimiters when it must be parenthesized.</summary>
internal static class RenderedGrouping
{
    /// <summary>Returns true only when the grouped text stays inside the rendered-length limit every renderer shares.</summary>
    internal static bool TryGroup(
        string expression,
        GenerationInputSyntax syntax,
        out string grouped)
    {
        grouped = string.Empty;
        var delimiter = syntax.ExpressionGroupingDelimiter;
        if (delimiter is null ||
            string.IsNullOrEmpty(delimiter.OpeningDelimiter) ||
            string.IsNullOrEmpty(delimiter.ClosingDelimiter))
        {
            return false;
        }

        grouped = delimiter.OpeningDelimiter + expression + delimiter.ClosingDelimiter;
        return grouped.Length <= RenderLimit.MaximumRenderedLength;
    }
}
