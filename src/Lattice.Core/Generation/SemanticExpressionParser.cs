namespace Lattice.Core.Generation;

/// <summary>
/// The single entry point for parsing an expression source into the language-neutral model. Tokenizing is
/// done by <see cref="SemanticExpressionTokenizer"/> and precedence climbing by
/// <see cref="SemanticExpressionSyntaxParser"/>; this type only picks the parse the caller asks for.
/// </summary>
internal static class SemanticExpressionParser
{
    public static bool TryParse(
        string kind,
        string source,
        GenerationInputSyntax? syntax,
        out SemanticExpression? expression)
    {
        expression = null;
        if (syntax is null)
        {
            return false;
        }

        switch (kind)
        {
            case "arithmetic":
                return TryParseArithmetic(source, syntax, out expression);
            case "boolean":
                return BooleanExpressionNormalizer.TryParse(source, syntax, out expression);
            case "value":
                return TryParseValue(source, syntax, out expression);
            case "text":
                expression = new SemanticTextExpression(source);
                return !string.IsNullOrWhiteSpace(source) && SemanticExpressionAnalysis.IsValid(expression);
            case "arguments":
                if (string.IsNullOrWhiteSpace(source) ||
                    source.Length > SemanticExpressionLimits.MaximumSourceLength ||
                    !SemanticExpressionTokenizer.TryTokenize(source, syntax, out var argumentTokens))
                {
                    return false;
                }

                var parser = new SemanticExpressionSyntaxParser(argumentTokens, syntax);
                if (!parser.TryParseArgumentValues(out var values))
                {
                    return false;
                }

                expression = new SemanticArgumentsExpression(values);
                return SemanticExpressionAnalysis.IsValid(expression);
            case "functionCall":
                return TryParseSyntax(source, syntax, out expression) &&
                    expression is SemanticFunctionCallExpression;
            default:
                return false;
        }
    }

    public static bool TryParseArithmetic(
        string source,
        GenerationInputSyntax syntax,
        out SemanticExpression? expression) =>
        TryParseSyntax(source, syntax, out expression) &&
        SemanticExpressionAnalysis.IsArithmetic(expression!);

    public static bool TryParseValue(
        string source,
        GenerationInputSyntax syntax,
        out SemanticExpression? expression) =>
        TryParseSyntax(source, syntax, out expression) &&
        SemanticExpressionAnalysis.IsValue(expression!);

    public static bool TryParseBoolean(
        string source,
        GenerationInputSyntax syntax,
        out SemanticExpression? expression) =>
        TryParseSyntax(source, syntax, out expression) &&
        SemanticExpressionAnalysis.IsBoolean(expression!);

    public static bool TryParseSyntax(
        string source,
        GenerationInputSyntax syntax,
        out SemanticExpression? expression)
    {
        expression = null;
        if (string.IsNullOrWhiteSpace(source) ||
            source.Length > SemanticExpressionLimits.MaximumSourceLength ||
            syntax.ExpressionOperators.IsDefaultOrEmpty ||
            !SemanticExpressionTokenizer.TryTokenize(source, syntax, out var tokens))
        {
            return false;
        }

        var parser = new SemanticExpressionSyntaxParser(tokens, syntax);
        return parser.TryParse(out expression) &&
            SemanticExpressionAnalysis.IsValid(expression);
    }

    public static string GetOperatorKind(SemanticExpressionOperator expressionOperator) =>
        SemanticOperatorVocabulary.GetOperatorKind(expressionOperator);
}
