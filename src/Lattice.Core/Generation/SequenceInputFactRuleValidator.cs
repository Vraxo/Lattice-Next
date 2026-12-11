using System.Collections.Immutable;
using System.Globalization;

namespace Lattice.Core.Generation;

/// <summary>
/// Implements each sequence-input validation kind: what one rule accepts and rejects. The caller decides
/// which rules apply and what error to report.
/// </summary>
internal static class SequenceInputFactRuleValidator
{
    internal static bool TryValidateArithmeticCollection(
        IReadOnlyDictionary<string, SequenceSemanticFact> facts,
        SequenceInputFactValidation validation)
    {
        if (!SequenceInputFactAccessor.TryGetExpressionCollection(facts, validation.FactId, validation.ValueId, out var expressions) ||
            !SequenceInputFactAccessor.TryGetCollection(facts, validation.RelatedFactId, validation.RelatedValueId, out var parameters) ||
            !SequenceInputFactAccessor.TryGetCollection(facts, validation.AdditionalFactId, validation.AdditionalValueId, out var localNames) ||
            expressions.Length == 0 ||
            expressions.Length != localNames.Length)
        {
            return false;
        }

        var available = parameters.ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < expressions.Length; index++)
        {
            if (!SemanticExpressionAnalysis.IsArithmetic(expressions[index]) ||
                !SemanticExpressionAnalysis.ReferencesOnlyAvailableNames(expressions[index], available))
            {
                return false;
            }

            available.Add(localNames[index]);
        }

        return true;
    }

    internal static bool TryValidateArithmeticValue(
        IReadOnlyDictionary<string, SequenceSemanticFact> facts,
        SequenceInputFactValidation validation)
    {
        if (!SequenceInputFactAccessor.TryGetExpression(facts, validation.FactId, validation.ValueId, out var expression) ||
            !SequenceInputFactAccessor.TryGetCollection(facts, validation.RelatedFactId, validation.RelatedValueId, out var parameters) ||
            !SequenceInputFactAccessor.TryGetCollection(facts, validation.AdditionalFactId, validation.AdditionalValueId, out var localNames) ||
            !SemanticExpressionAnalysis.IsArithmetic(expression))
        {
            return false;
        }

        var available = parameters.Concat(localNames)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return SemanticExpressionAnalysis.ReferencesOnlyAvailableNames(
                expression, available, allowFunctionCalls: true) &&
            SemanticExpressionAnalysis.ReferencesAnyName(expression, localNames);
    }

    internal static bool TryValidateComparisonValue(
        IReadOnlyDictionary<string, SequenceSemanticFact> facts,
        SequenceInputFactValidation validation)
    {
        return SequenceInputFactAccessor.TryGetExpression(facts, validation.FactId, validation.ValueId, out var expression) &&
            IsComparison(expression) &&
            SequenceInputFactAccessor.TryGetCollection(facts, validation.RelatedFactId, validation.RelatedValueId, out var parameters) &&
            SemanticExpressionAnalysis.ReferencesOnlyAvailableNames(
                expression, parameters.ToHashSet(StringComparer.OrdinalIgnoreCase));
    }

    internal static bool TryValidateArithmeticExpressionReferences(
        IReadOnlyDictionary<string, SequenceSemanticFact> facts,
        SequenceInputFactValidation validation)
    {
        return SequenceInputFactAccessor.TryGetExpression(facts, validation.FactId, validation.ValueId, out var expression) &&
            SequenceInputFactAccessor.TryGetCollection(facts, validation.RelatedFactId, validation.RelatedValueId, out var parameters) &&
            SemanticExpressionAnalysis.IsArithmetic(expression) &&
            SemanticExpressionAnalysis.ReferencesOnlyAvailableNames(
                expression, parameters.ToHashSet(StringComparer.OrdinalIgnoreCase));
    }

    internal static bool TryValidateBooleanExpressionCollectionReferences(
        IReadOnlyDictionary<string, SequenceSemanticFact> facts,
        SequenceInputFactValidation validation)
    {
        return SequenceInputFactAccessor.TryGetExpressionCollection(facts, validation.FactId, validation.ValueId, out var expressions) &&
            SequenceInputFactAccessor.TryGetCollection(facts, validation.RelatedFactId, validation.RelatedValueId, out var parameters) &&
            expressions.Length > 0 &&
            expressions.All(expression =>
                SemanticExpressionAnalysis.IsBoolean(expression) &&
                SemanticExpressionAnalysis.ReferencesOnlyAvailableNames(
                    expression, parameters.ToHashSet(StringComparer.OrdinalIgnoreCase)));
    }

    internal static bool TryValidateValueExpressionCollectionReferences(
        IReadOnlyDictionary<string, SequenceSemanticFact> facts,
        SequenceInputFactValidation validation)
    {
        return SequenceInputFactAccessor.TryGetExpressionCollection(facts, validation.FactId, validation.ValueId, out var expressions) &&
            SequenceInputFactAccessor.TryGetCollection(facts, validation.RelatedFactId, validation.RelatedValueId, out var parameters) &&
            expressions.Length > 0 &&
            expressions.All(expression =>
                SemanticExpressionAnalysis.IsValue(expression) &&
                SemanticExpressionAnalysis.ReferencesOnlyAvailableNames(
                    expression, parameters.ToHashSet(StringComparer.OrdinalIgnoreCase)));
    }

    internal static bool TryValidateOrderedArithmeticFunctionExpressions(
        IReadOnlyDictionary<string, SequenceSemanticFact> facts,
        SequenceInputFactValidation validation,
        GenerationInputSyntax? inputSyntax)
    {
        if (inputSyntax?.FunctionCallFormat is not { } functionCallFormat ||
            !SequenceInputFactAccessor.TryGetExpressionCollection(facts, validation.FactId, validation.ValueId, out var expressions) ||
            !SequenceInputFactAccessor.TryGetCollection(facts, validation.RelatedFactId, validation.RelatedValueId, out var parameterLists) ||
            !SequenceInputFactAccessor.TryGetCollection(facts, validation.AdditionalFactId, validation.AdditionalValueId, out var functionNames) ||
            expressions.Length == 0 ||
            expressions.Length != parameterLists.Length ||
            expressions.Length != functionNames.Length)
        {
            return false;
        }

        var previousFunctions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var definedFunctions = functionNames.ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < expressions.Length; index++)
        {
            var parameters = parameterLists[index]
                .Split(functionCallFormat.ArgumentSeparator,
                    StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (parameters.Length == 0 ||
                parameters.Any(parameter =>
                    !GenerationInputSyntaxParser.IsIdentifier(parameter, inputSyntax)) ||
                parameters.Distinct(StringComparer.OrdinalIgnoreCase).Count() != parameters.Length ||
                !SemanticExpressionAnalysis.IsArithmetic(expressions[index]))
            {
                return false;
            }

            var availableNames = parameters.Concat(previousFunctions)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var calledFunctions = SemanticExpressionAnalysis.GetFunctionNames(expressions[index]);
            if (!SemanticExpressionAnalysis.ReferencesOnlyAvailableNames(
                    expressions[index],
                    availableNames,
                    allowFunctionCalls: true) ||
                calledFunctions.Any(functionName =>
                    definedFunctions.Contains(functionName) && !previousFunctions.Contains(functionName)) ||
                (index > 0 && !calledFunctions.Any(previousFunctions.Contains)))
            {
                return false;
            }

            previousFunctions.Add(functionNames[index]);
        }

        return true;
    }

    internal static bool TryValidateLastNumericFunctionCall(
        IReadOnlyDictionary<string, SequenceSemanticFact> facts,
        SequenceInputFactValidation validation,
        GenerationInputSyntax? inputSyntax)
    {
        if (!SequenceInputFactAccessor.TryGetExpression(facts, validation.FactId, validation.ValueId, out var expression) ||
            expression is not SemanticFunctionCallExpression call ||
            !SequenceInputFactAccessor.TryGetCollection(facts, validation.RelatedFactId, validation.RelatedValueId, out var functionNames) ||
            !SequenceInputFactAccessor.TryGetCollection(facts, validation.AdditionalFactId, validation.AdditionalValueId, out var parameterLists) ||
            inputSyntax?.FunctionCallFormat is not { } functionCallFormat)
        {
            return false;
        }

        var parameters = parameterLists[^1]
            .Split(functionCallFormat.ArgumentSeparator,
                StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return call.Name.Equals(functionNames[^1], StringComparison.OrdinalIgnoreCase) &&
            call.Arguments.Length == parameters.Length &&
            call.Arguments.Length > 0 &&
            call.Arguments.All(IsNumericLiteralExpression);
    }

    internal static bool TryValidateMatchingCollections(
        IReadOnlyDictionary<string, SequenceSemanticFact> facts,
        SequenceInputFactValidation validation)
    {
        return SequenceInputFactAccessor.TryGetCollectionLength(facts, validation.FactId, validation.ValueId, out var firstLength) &&
            SequenceInputFactAccessor.TryGetCollectionLength(facts, validation.RelatedFactId, validation.RelatedValueId, out var secondLength) &&
            firstLength > 0 && firstLength == secondLength;
    }

    internal static bool TryValidateValueExpressionReferences(
        IReadOnlyDictionary<string, SequenceSemanticFact> facts,
        SequenceInputFactValidation validation)
    {
        return SequenceInputFactAccessor.TryGetExpression(facts, validation.FactId, validation.ValueId, out var expression) &&
            SequenceInputFactAccessor.TryGetCollection(facts, validation.RelatedFactId, validation.RelatedValueId, out var parameters) &&
            SemanticExpressionAnalysis.IsValue(expression) &&
            SemanticExpressionAnalysis.ReferencesOnlyAvailableNames(
                expression, parameters.ToHashSet(StringComparer.OrdinalIgnoreCase));
    }

    internal static bool TryValidateFunctionCall(
        IReadOnlyDictionary<string, SequenceSemanticFact> facts,
        SequenceInputFactValidation validation,
        bool allowStringArguments = false)
    {
        if (!SequenceInputFactAccessor.TryGetExpression(facts, validation.FactId, validation.ValueId, out var expression) ||
            expression is not SemanticFunctionCallExpression call ||
            !SequenceInputFactAccessor.TryGetValue(facts, validation.RelatedFactId, validation.RelatedValueId, out var functionName) ||
            !SequenceInputFactAccessor.TryGetCollection(facts, validation.AdditionalFactId, validation.AdditionalValueId, out var parameters))
        {
            return false;
        }

        return call.Name.Equals(functionName, StringComparison.OrdinalIgnoreCase) &&
            call.Arguments.Length == parameters.Length &&
            call.Arguments.Length > 0 &&
            call.Arguments.All(argument => IsNumericLiteralExpression(argument) ||
                (allowStringArguments && argument is SemanticTextExpression));
    }

    internal static bool TryValidateAscendingIntegerRange(
        IReadOnlyDictionary<string, SequenceSemanticFact> facts,
        SequenceInputFactValidation validation)
    {
        return SequenceInputFactAccessor.TryGetValue(facts, validation.FactId, validation.ValueId, out var startText) &&
            SequenceInputFactAccessor.TryGetValue(facts, validation.RelatedFactId, validation.RelatedValueId, out var endText) &&
            int.TryParse(startText, NumberStyles.None, CultureInfo.InvariantCulture, out var start) &&
            int.TryParse(endText, NumberStyles.None, CultureInfo.InvariantCulture, out var end) &&
            end > start;
    }

    internal static bool IsNumericLiteralExpression(SemanticExpression expression) =>
        expression is SemanticNumberExpression ||
        expression is SemanticUnaryExpression
        {
            Operator: SemanticExpressionOperator.Positive or SemanticExpressionOperator.Negative,
            Operand: SemanticNumberExpression
        };

    internal static bool IsComparison(SemanticExpression expression) =>
        expression is SemanticBinaryExpression binary &&
        IsComparisonOperator(binary.Operator) &&
        SemanticExpressionAnalysis.IsValue(binary.Left) &&
        SemanticExpressionAnalysis.IsValue(binary.Right);

    internal static bool IsComparisonOperator(SemanticExpressionOperator expressionOperator) =>
        expressionOperator is SemanticExpressionOperator.Equal or
            SemanticExpressionOperator.NotEqual or
            SemanticExpressionOperator.LessThan or
            SemanticExpressionOperator.LessThanOrEqual or
            SemanticExpressionOperator.GreaterThan or
            SemanticExpressionOperator.GreaterThanOrEqual;
}
