using System.Collections.Immutable;

namespace Lattice.Core.Generation;

internal static class SemanticExpressionAnalysis
{
    private enum KnownValueType
    {
        Number,
        Text,
        Boolean
    }

    public static bool IsValid(SemanticExpression? expression) =>
        SemanticExpressionValidator.IsValid(expression);

    public static bool IsArithmetic(SemanticExpression expression) =>
        IsValid(expression) && IsArithmeticCore(expression);

    public static bool IsValue(SemanticExpression expression) =>
        IsValid(expression) && IsValueCore(expression);

    public static bool IsBoolean(SemanticExpression expression) =>
        IsValid(expression) && IsBooleanCore(expression);

    public static bool ReferencesOnlyAvailableNames(
        SemanticExpression expression,
        HashSet<string> availableNames,
        bool allowFunctionCalls = false,
        HashSet<string>? availableFunctions = null) =>
        SemanticExpressionNameAnalyzer.ReferencesOnlyAvailableNames(
            expression, availableNames, allowFunctionCalls, availableFunctions);

    public static bool ReferencesAnyName(
        SemanticExpression expression,
        IEnumerable<string> names,
        StringComparer? comparer = null) =>
        SemanticExpressionNameAnalyzer.ReferencesAnyName(expression, names, comparer);

    public static ImmutableArray<string> GetFunctionNames(SemanticExpression expression) =>
        SemanticExpressionNameAnalyzer.GetFunctionNames(expression);

    /// <summary>
    /// Returns the variable references in an expression, in first-appearance order. These references
    /// are the request-derived data dependencies of the expression.
    /// </summary>
    public static ImmutableArray<string> GetReferencedNames(SemanticExpression expression) =>
        SemanticExpressionNameAnalyzer.GetReferencedNames(expression);

    /// <summary>
    /// Returns the variable names an expression introduces for its own scope, in first-appearance
    /// order: the item a sort or generator binds to walk the collection it is given.
    /// </summary>
    public static ImmutableArray<string> GetBoundNames(SemanticExpression expression) =>
        SemanticExpressionNameAnalyzer.GetBoundNames(expression);

    private static bool IsArithmeticCore(SemanticExpression expression) => expression switch
    {
        SemanticNameExpression => true,
        SemanticApiExpression => true,
        SemanticMemberAccessExpression => true,
        SemanticMethodCallExpression => true,
        SemanticSubscriptExpression => true,
        SemanticNumberExpression => true,
        SemanticFunctionCallExpression call => call.Arguments.All(IsArithmeticCore),
        SemanticUnaryExpression unary when unary.Operator is
            SemanticExpressionOperator.Positive or SemanticExpressionOperator.Negative =>
            IsArithmeticCore(unary.Operand),
        SemanticBinaryExpression binary when binary.Operator is
            SemanticExpressionOperator.Add or
            SemanticExpressionOperator.Subtract or
            SemanticExpressionOperator.Multiply or
            SemanticExpressionOperator.Divide or
            SemanticExpressionOperator.Remainder =>
            IsArithmeticCore(binary.Left) && IsArithmeticCore(binary.Right),
        _ => false
    };

    private static bool IsBooleanCore(SemanticExpression expression) => expression switch
    {
        SemanticBooleanExpression => true,
        SemanticUnaryExpression { Operator: SemanticExpressionOperator.Not } unary =>
            IsBooleanCore(unary.Operand),
        SemanticBinaryExpression { Operator: SemanticExpressionOperator.And or SemanticExpressionOperator.Or } binary =>
            IsBooleanCore(binary.Left) && IsBooleanCore(binary.Right),
        SemanticBinaryExpression { Operator: SemanticExpressionOperator.Equal or
            SemanticExpressionOperator.NotEqual or
            SemanticExpressionOperator.LessThan or
            SemanticExpressionOperator.LessThanOrEqual or
            SemanticExpressionOperator.GreaterThan or
            SemanticExpressionOperator.GreaterThanOrEqual } binary =>
            IsValueCore(binary.Left) && IsValueCore(binary.Right) &&
            AreKnownOperandTypesCompatible(binary.Left, binary.Right),
        _ => false
    };

    private static bool AreKnownOperandTypesCompatible(
        SemanticExpression left,
        SemanticExpression right)
    {
        var leftType = GetKnownValueType(left);
        var rightType = GetKnownValueType(right);
        return leftType is null || rightType is null || leftType == rightType;
    }

    private static KnownValueType? GetKnownValueType(SemanticExpression expression) => expression switch
    {
        SemanticTextExpression => KnownValueType.Text,
        SemanticBooleanExpression => KnownValueType.Boolean,
        SemanticNumberExpression or SemanticUnaryExpression or SemanticBinaryExpression or SemanticFunctionCallExpression => KnownValueType.Number,
        SemanticConversionExpression conversion => conversion.Target switch
        {
            SemanticValueKind.Number => KnownValueType.Number,
            SemanticValueKind.Text => KnownValueType.Text,
            _ => null
        },
        SemanticTextTemplateExpression => KnownValueType.Text,
        SemanticLengthExpression or SemanticTotalExpression => KnownValueType.Number,
        SemanticFilterExpression or SemanticPlaceholderMappingExpression or SemanticApiExpression => null,
        SemanticCaseFoldExpression => KnownValueType.Text,
        SemanticSubscriptExpression or SemanticSortExpression or SemanticGeneratorExpression or
            SemanticTupleExpression or SemanticRangeExpression => null,
        SemanticProgramArgumentExpression => KnownValueType.Text,
        _ => null
    };

    private static bool IsValueCore(SemanticExpression expression) =>
        expression is SemanticTextExpression or SemanticBooleanExpression or
        SemanticListLiteralExpression or SemanticRecordLiteralExpression or
        SemanticMapLiteralExpression or SemanticArgumentsExpression or SemanticSortExpression or
        SemanticRangeExpression ||
        expression is SemanticConversionExpression or SemanticTextTemplateExpression or
        SemanticFilterExpression or SemanticApiExpression ||
        IsArithmeticCore(expression);
}
