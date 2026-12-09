namespace Lattice.Core.Generation;

/// <summary>Spells the conversion of one rendered value using the pack's format for the target kind.</summary>
internal static class ConversionFormatRenderer
{
    /// <summary>
    /// Renders one value converted to the target kind, so a request never names a language construct.
    /// </summary>
    internal static bool TryFormatConversion(
        SemanticValueKind target,
        string renderedValue,
        GenerationLanguagePack languagePack,
        out string rendered)
    {
        rendered = string.Empty;
        if (languagePack.ConversionFormats.IsDefaultOrEmpty)
        {
            return false;
        }

        var format = languagePack.ConversionFormats.FirstOrDefault(candidate =>
            string.Equals(candidate.Target, target.ToString(), StringComparison.Ordinal));
        if (format is null)
        {
            return false;
        }

        rendered = format.Format.Replace("{0}", renderedValue, StringComparison.Ordinal);
        return rendered.Length > 0;
    }
}
