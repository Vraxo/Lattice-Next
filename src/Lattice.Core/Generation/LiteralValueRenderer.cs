namespace Lattice.Core.Generation;

/// <summary>
/// Renders one entry value of a record or map literal. A literal style may spell plain text values its own
/// way, such as Python's dict style quoting every string with single quotes; anything the style cannot spell
/// safely keeps the language's canonical string literal.
/// </summary>
internal static class LiteralValueRenderer
{
    internal static bool TryRenderValue(
        SemanticExpression value,
        GenerationRecordLiteralFormat literal,
        GenerationLanguagePack languagePack,
        GenerationInputSyntax syntax,
        out string rendered)
    {
        rendered = string.Empty;
        if (literal.TextFormat is { } textFormat &&
            value is SemanticTextExpression text &&
            text.Value.All(character => character is not ('\'' or '"' or '\\' or '\n' or '\r')))
        {
            rendered = textFormat.Replace("{0}", text.Value, StringComparison.Ordinal);
            return true;
        }

        return SemanticExpressionRenderer.TryRenderChild(
            value, languagePack, syntax, parentPrecedence: 0, isRightOperand: false, out rendered);
    }
}
