using System.Globalization;

namespace Lattice.Core.Generation;

/// <summary>Builds the small arithmetic and comparison expressions a game detector needs.</summary>
internal static class SemanticGameExpressionFactory
{
    internal static SemanticExpression Number(decimal value) =>
        new SemanticNumberExpression(value.ToString(CultureInfo.InvariantCulture));

    internal static SemanticExpression Add(SemanticExpression left, SemanticExpression right) =>
        new SemanticBinaryExpression(SemanticExpressionOperator.Add, left, right);

    internal static SemanticExpression Subtract(SemanticExpression left, SemanticExpression right) =>
        new SemanticBinaryExpression(SemanticExpressionOperator.Subtract, left, right);

    internal static SemanticExpression Compare(
        SemanticExpressionOperator operation,
        SemanticExpression left,
        SemanticExpression right) =>
        new SemanticBinaryExpression(operation, left, right);

    internal static SemanticExpression And(SemanticExpression left, SemanticExpression right) =>
        new SemanticBinaryExpression(SemanticExpressionOperator.And, left, right);
}
