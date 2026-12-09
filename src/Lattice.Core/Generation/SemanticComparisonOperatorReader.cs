namespace Lattice.Core.Generation;

/// <summary>Reads the comparison a class guard spells and the update a class method applies to a field.</summary>
internal static class SemanticComparisonOperatorReader
{
    internal static bool TryReadOperator(string text, out SemanticExpressionOperator comparison)
    {
        comparison = default;
        return Enum.TryParse(text, ignoreCase: false, out comparison) &&
            Enum.IsDefined(comparison) &&
            comparison is SemanticExpressionOperator.Equal or
                SemanticExpressionOperator.NotEqual or
                SemanticExpressionOperator.LessThan or
                SemanticExpressionOperator.LessThanOrEqual or
                SemanticExpressionOperator.GreaterThan or
                SemanticExpressionOperator.GreaterThanOrEqual;
    }

    internal static bool TryReadUpdateOperator(string text, out SemanticExpressionOperator updateOperator)
    {
        updateOperator = default;
        return Enum.TryParse(text, ignoreCase: false, out updateOperator) &&
            Enum.IsDefined(updateOperator) &&
            updateOperator is SemanticExpressionOperator.Add or SemanticExpressionOperator.Subtract;
    }
}
