namespace Lattice.Core.Generation;

/// <summary>
/// The one entry point for spelling a semantic expression. The container kinds (member access, subscripts,
/// ranges, filters, generators, sorts, and case folds) and the operator kinds are spelled by the modules in
/// this folder; the literal shapes are spelled by <see cref="LiteralExpressionRenderer"/> and the call
/// shapes by <see cref="CallExpressionRenderer"/>.
/// </summary>
internal static class SemanticExpressionRenderer
{
    public static bool TryRender(
        SemanticExpression expression,
        GenerationLanguagePack? languagePack,
        out string rendered)
    {
        rendered = string.Empty;
        if (languagePack?.InputSyntax is not { } syntax ||
            !SemanticExpressionAnalysis.IsValid(expression) ||
            !TryRenderCore(expression, languagePack, syntax, out rendered, out _))
        {
            rendered = string.Empty;
            return false;
        }

        return RenderedLengthGuard.IsRenderable(rendered);
    }

    public static bool TryRenderOperator(
        SemanticExpressionOperator expressionOperator,
        GenerationLanguagePack? languagePack,
        out string token)
    {
        token = string.Empty;
        if (languagePack?.InputSyntax is not { } syntax ||
            !OperatorTokenizer.TryFindFormat(syntax, expressionOperator, out var format))
        {
            return false;
        }

        token = format.Token;
        return true;
    }

    /// <summary>Turns a rendered expression into a primary expression by grouping it when needed.</summary>
    internal static bool TryRenderChild(
        SemanticExpression expression,
        GenerationLanguagePack languagePack,
        GenerationInputSyntax syntax,
        int parentPrecedence,
        bool isRightOperand,
        out string rendered)
    {
        rendered = string.Empty;
        if (!TryRenderCore(expression, languagePack, syntax, out rendered, out var precedence))
        {
            return false;
        }

        if (NeedsGrouping(expression, precedence, parentPrecedence, isRightOperand))
        {
            if (!RenderedGrouping.TryGroup(rendered, syntax, out var grouped))
            {
                return false;
            }

            rendered = grouped;
        }

        return RenderedLengthGuard.WithinLimit(rendered);
    }

    /// <summary>
    /// Spells one expression without grouping, choosing the module that owns its shape. The module also reports the
    /// binding strength it spelled at, which is what decides whether the caller has to group the result.
    /// </summary>
    private static bool TryRenderCore(
        SemanticExpression expression,
        GenerationLanguagePack languagePack,
        GenerationInputSyntax syntax,
        out string rendered,
        out int precedence)
    {
        rendered = string.Empty;
        precedence = RenderPrecedence.Primary;

        if (OperatorExpressionRenderer.TryRender(expression, languagePack, syntax, out rendered, out precedence))
        {
            return true;
        }

        if (ContainerExpressionRenderer.TryRender(expression, languagePack, syntax, out rendered, out precedence))
        {
            return true;
        }

        if (CallExpressionRenderer.TryRender(expression, languagePack, syntax, out rendered, out precedence))
        {
            return true;
        }

        return LiteralExpressionRenderer.TryRender(expression, languagePack, syntax, out rendered, out precedence);
    }

    /// <summary>
    /// True when the spelled expression binds looser than its parent, or binds exactly as tightly on the right
    /// of a binary operator and so has to be parenthesised to keep the tree the request described.
    /// </summary>
    private static bool NeedsGrouping(
        SemanticExpression expression,
        int precedence,
        int parentPrecedence,
        bool isRightOperand) =>
        precedence < parentPrecedence ||
        (precedence == parentPrecedence && isRightOperand && expression is SemanticBinaryExpression);
}
