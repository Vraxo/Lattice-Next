namespace Lattice.Core.Generation;

/// <summary>Spells prefix and infix operators using the pack's declared operator formats.</summary>
internal static class OperatorExpressionRenderer
{
    internal static bool TryRender(
        SemanticExpression expression,
        GenerationLanguagePack languagePack,
        GenerationInputSyntax syntax,
        out string rendered,
        out int precedence)
    {
        rendered = string.Empty;
        precedence = RenderPrecedence.Primary;
        if (expression is SemanticUnaryExpression unary)
        {
            if (!OperatorTokenizer.TryFindFormat(syntax, unary.Operator, out var prefixFormat) ||
                prefixFormat.Fixity != "prefix" ||
                !RenderChild(
                    unary.Operand,
                    languagePack,
                    syntax,
                    prefixFormat.Precedence,
                    isRightOperand: true,
                    out var operand))
            {
                return false;
            }

            var separator = prefixFormat.Token.Any(char.IsLetter) ? " " : string.Empty;
            rendered = prefixFormat.Token + separator + operand;
            precedence = prefixFormat.Precedence;
        }
        else if (expression is SemanticBinaryExpression binary)
        {
            if (!OperatorTokenizer.TryFindFormat(syntax, binary.Operator, out var infixFormat) ||
                infixFormat.Fixity != "infix" ||
                !RenderChild(
                    binary.Left,
                    languagePack,
                    syntax,
                    infixFormat.Precedence,
                    isRightOperand: false,
                    out var left) ||
                !RenderChild(
                    binary.Right,
                    languagePack,
                    syntax,
                    infixFormat.Precedence,
                    isRightOperand: true,
                    out var right))
            {
                return false;
            }

            rendered = $"{left} {infixFormat.Token} {right}";
            precedence = infixFormat.Precedence;
        }
        else
        {
            rendered = string.Empty;
            precedence = RenderPrecedence.Primary;
            return false;
        }

        return RenderedLengthGuard.WithinLimit(rendered);
    }

    /// <summary>Renders one child expression at the precedence its operator format declares.</summary>
    private static bool RenderChild(
        SemanticExpression expression,
        GenerationLanguagePack languagePack,
        GenerationInputSyntax syntax,
        int parentPrecedence,
        bool isRightOperand,
        out string rendered) =>
        SemanticExpressionRenderer.TryRenderChild(
            expression,
            languagePack,
            syntax,
            parentPrecedence,
            isRightOperand,
            out rendered);
}
