namespace Lattice.Core.Generation;

/// <summary>The operator vocabulary the language-neutral model shares with its language packs.</summary>
internal static class SemanticOperatorVocabulary
{
    internal static string GetOperatorKind(SemanticExpressionOperator expressionOperator) => expressionOperator switch
    {
        SemanticExpressionOperator.Add => "add",
        SemanticExpressionOperator.Subtract => "subtract",
        SemanticExpressionOperator.Multiply => "multiply",
        SemanticExpressionOperator.Divide => "divide",
        SemanticExpressionOperator.Remainder => "remainder",
        SemanticExpressionOperator.Equal => "equal",
        SemanticExpressionOperator.NotEqual => "notEqual",
        SemanticExpressionOperator.LessThan => "lessThan",
        SemanticExpressionOperator.LessThanOrEqual => "lessThanOrEqual",
        SemanticExpressionOperator.GreaterThan => "greaterThan",
        SemanticExpressionOperator.GreaterThanOrEqual => "greaterThanOrEqual",
        SemanticExpressionOperator.And => "and",
        SemanticExpressionOperator.Or => "or",
        SemanticExpressionOperator.Not => "not",
        SemanticExpressionOperator.Positive => "positive",
        SemanticExpressionOperator.Negative => "negative",
        _ => string.Empty
    };

    internal static bool IsComparisonOperator(SemanticExpressionOperator expressionOperator) =>
        expressionOperator is SemanticExpressionOperator.Equal or
            SemanticExpressionOperator.NotEqual or
            SemanticExpressionOperator.LessThan or
            SemanticExpressionOperator.LessThanOrEqual or
            SemanticExpressionOperator.GreaterThan or
            SemanticExpressionOperator.GreaterThanOrEqual;

    internal static bool TryMapOperatorKind(string kind, out SemanticExpressionOperator expressionOperator)
    {
        expressionOperator = kind switch
        {
            "add" => SemanticExpressionOperator.Add,
            "subtract" => SemanticExpressionOperator.Subtract,
            "multiply" => SemanticExpressionOperator.Multiply,
            "divide" => SemanticExpressionOperator.Divide,
            "remainder" => SemanticExpressionOperator.Remainder,
            "equal" => SemanticExpressionOperator.Equal,
            "notEqual" => SemanticExpressionOperator.NotEqual,
            "lessThan" => SemanticExpressionOperator.LessThan,
            "lessThanOrEqual" => SemanticExpressionOperator.LessThanOrEqual,
            "greaterThan" => SemanticExpressionOperator.GreaterThan,
            "greaterThanOrEqual" => SemanticExpressionOperator.GreaterThanOrEqual,
            "and" => SemanticExpressionOperator.And,
            "or" => SemanticExpressionOperator.Or,
            "not" => SemanticExpressionOperator.Not,
            "positive" => SemanticExpressionOperator.Positive,
            "negative" => SemanticExpressionOperator.Negative,
            _ => (SemanticExpressionOperator)(-1)
        };

        return Enum.IsDefined(expressionOperator);
    }
}
