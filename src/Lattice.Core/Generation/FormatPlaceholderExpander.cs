namespace Lattice.Core.Generation;

/// <summary>Applies the pack's positional-format templates (total, filter, sort) to already rendered text.</summary>
internal static class FormatPlaceholderExpander
{
    /// <summary>Expands the pack's total-expression format with the rendered source.</summary>
    internal static bool TryExpandTotal(
        GenerationLanguagePack languagePack,
        string renderedSource,
        out string rendered)
    {
        rendered = string.Empty;
        if (languagePack.TotalExpressionFormat is not { } totalFormat ||
            !totalFormat.Contains("{0}", StringComparison.Ordinal))
        {
            return false;
        }

        rendered = totalFormat.Replace("{0}", renderedSource, StringComparison.Ordinal);
        return true;
    }

    /// <summary>Expands the pack's filter-expression format with the item name, source, and predicate.</summary>
    internal static bool TryExpandFilter(
        GenerationLanguagePack languagePack,
        string itemName,
        string renderedSource,
        string renderedPredicate,
        out string rendered)
    {
        rendered = string.Empty;
        if (languagePack.FilterExpressionFormat is not { } filterFormat ||
            !filterFormat.Contains("{0}", StringComparison.Ordinal) ||
            !filterFormat.Contains("{1}", StringComparison.Ordinal) ||
            !filterFormat.Contains("{2}", StringComparison.Ordinal) ||
            !filterFormat.Contains("{3}", StringComparison.Ordinal))
        {
            return false;
        }

        rendered = filterFormat
            .Replace("{0}", itemName, StringComparison.Ordinal)
            .Replace("{1}", itemName, StringComparison.Ordinal)
            .Replace("{2}", renderedSource, StringComparison.Ordinal)
            .Replace("{3}", renderedPredicate, StringComparison.Ordinal);
        return true;
    }
}
