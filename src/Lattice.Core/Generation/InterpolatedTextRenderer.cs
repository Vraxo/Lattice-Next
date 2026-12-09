namespace Lattice.Core.Generation;

/// <summary>
/// Spells one text value built from literal fragments and embedded values using the pack's
/// interpolation format. Embedded values are rendered by the caller's expression renderer so this type
/// never has to know which expression kinds exist.
/// </summary>
internal static class InterpolatedTextRenderer
{
    internal delegate bool ExpressionRenderer(SemanticExpression expression, out string rendered);

    /// <summary>Renders one text template, or returns false when the pack cannot spell it.</summary>
    internal static bool TryRenderTemplate(
        SemanticTextTemplateExpression template,
        GenerationLanguagePack languagePack,
        ExpressionRenderer renderExpression,
        out string rendered)
    {
        rendered = string.Empty;
        if (languagePack.InterpolationFormat is not { } interpolation ||
            template.Parts.IsDefaultOrEmpty)
        {
            return false;
        }

        var builder = new System.Text.StringBuilder(interpolation.Opening);
        foreach (var part in template.Parts)
        {
            if (part is SemanticTextExpression text)
            {
                var literal = SequenceGenerationPipeline.EncodeStringLiteral(
                    text.Value,
                    languagePack.StringLiteralFormat);
                var opening = languagePack.StringLiteralFormat.OpeningDelimiter;
                var closing = languagePack.StringLiteralFormat.ClosingDelimiter;
                if (literal.Length < opening.Length + closing.Length)
                {
                    return false;
                }

                builder.Append(literal, opening.Length, literal.Length - opening.Length - closing.Length);
                continue;
            }

            if (!renderExpression(part, out var value))
            {
                return false;
            }

            builder.Append(interpolation.PlaceholderOpening).Append(value).Append(interpolation.PlaceholderClosing);
        }

        builder.Append(interpolation.Closing);
        rendered = builder.ToString();
        return true;
    }
}
