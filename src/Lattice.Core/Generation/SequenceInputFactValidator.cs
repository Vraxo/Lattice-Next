using System.Collections.Immutable;
using System.Globalization;

namespace Lattice.Core.Generation;

public static class SequenceInputFactValidator
{
    public static bool TryValidate(
        ImmutableArray<SequenceInputFactValidation> validations,
        ImmutableArray<SequenceSemanticFact> facts,
        out string? error) =>
        TryValidate(validations, facts, languagePack: null, out error);

    public static bool TryValidate(
        ImmutableArray<SequenceInputFactValidation> validations,
        ImmutableArray<SequenceSemanticFact> facts,
        GenerationLanguagePack? languagePack,
        out string? error)
    {
        error = null;
        if (validations.IsDefaultOrEmpty)
        {
            return true;
        }

        var factMap = facts.ToDictionary(fact => fact.Id, StringComparer.Ordinal);
        foreach (var validation in validations)
        {
            if (validation.AppliesWhenFactId is { } appliesWhenFactId &&
                !factMap.ContainsKey(appliesWhenFactId))
            {
                continue;
            }

            if (!factMap.ContainsKey(validation.FactId))
            {
                error = $"Semantic input validation '{validation.Id}' is missing its required source fact.";
                return false;
            }

            var inputSyntax = languagePack?.InputSyntax;
            var valid = validation.Kind switch
            {
                "identifierValue" => SequenceInputFactAccessor.TryGetValue(
                        factMap, validation.FactId, validation.ValueId, out var value) &&
                    GenerationInputSyntaxParser.IsIdentifier(value, inputSyntax),
                "integerValue" => SequenceInputFactAccessor.TryGetValue(
                        factMap, validation.FactId, validation.ValueId, out var integerValue) &&
                    int.TryParse(integerValue, NumberStyles.None, CultureInfo.InvariantCulture, out _),
                "ascendingIntegerRange" => SequenceInputFactRuleValidator.TryValidateAscendingIntegerRange(factMap, validation),
                "semanticCollection" => SequenceInputFactAccessor.TryGetSemanticCollection(
                        factMap, validation.FactId, validation.ValueId, out var semanticCollection) &&
                    SemanticCollectionValidator.IsValid(semanticCollection),
                "identifierCollection" => SequenceInputFactAccessor.TryGetCollection(
                        factMap, validation.FactId, validation.ValueId, out var identifiers) &&
                    identifiers.All(identifier =>
                        GenerationInputSyntaxParser.IsIdentifier(identifier, inputSyntax)),
                "uniqueCollection" => SequenceInputFactAccessor.TryGetCollection(
                        factMap, validation.FactId, validation.ValueId, out var uniqueValues) &&
                    uniqueValues.Distinct(StringComparer.OrdinalIgnoreCase).Count() == uniqueValues.Length,
                "disjointCollections" => SequenceInputFactAccessor.TryGetCollection(
                        factMap, validation.FactId, validation.ValueId, out var first) &&
                    SequenceInputFactAccessor.TryGetCollection(factMap, validation.RelatedFactId, validation.RelatedValueId, out var second) &&
                    !first.Intersect(second, StringComparer.OrdinalIgnoreCase).Any(),
                "arithmeticCollectionReferences" => SequenceInputFactRuleValidator.TryValidateArithmeticCollection(factMap, validation),
                "arithmeticValue" => SequenceInputFactAccessor.TryGetExpression(
                        factMap, validation.FactId, validation.ValueId, out var arithmeticValue) &&
                    SemanticExpressionAnalysis.IsArithmetic(arithmeticValue),
                "arithmeticValueReferences" => SequenceInputFactRuleValidator.TryValidateArithmeticValue(factMap, validation),
                "comparisonValueReferences" => SequenceInputFactRuleValidator.TryValidateComparisonValue(factMap, validation),
                "arithmeticExpressionReferences" => SequenceInputFactRuleValidator.TryValidateArithmeticExpressionReferences(factMap, validation),
                "booleanExpressionCollectionReferences" => SequenceInputFactRuleValidator.TryValidateBooleanExpressionCollectionReferences(factMap, validation),
                "valueExpressionReferences" => SequenceInputFactRuleValidator.TryValidateValueExpressionReferences(factMap, validation),
                "valueExpressionCollectionReferences" => SequenceInputFactRuleValidator.TryValidateValueExpressionCollectionReferences(factMap, validation),
                "matchingCollections" => SequenceInputFactRuleValidator.TryValidateMatchingCollections(factMap, validation),
                "orderedArithmeticFunctionExpressions" => SequenceInputFactRuleValidator.TryValidateOrderedArithmeticFunctionExpressions(
                    factMap, validation, inputSyntax),
                "matchingLastNumericFunctionCall" => SequenceInputFactRuleValidator.TryValidateLastNumericFunctionCall(
                    factMap, validation, inputSyntax),
                "matchingFunctionCall" => SequenceInputFactRuleValidator.TryValidateFunctionCall(factMap, validation, allowStringArguments: true),
                "matchingNumericFunctionCall" => SequenceInputFactRuleValidator.TryValidateFunctionCall(factMap, validation),
                _ => false
            };

            if (!valid)
            {
                error = $"Semantic input validation '{validation.Id}' rejected the extracted values.";
                return false;
            }
        }

        return true;
    }
}
