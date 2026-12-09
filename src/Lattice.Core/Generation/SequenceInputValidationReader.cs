using System.Collections.Immutable;
using System.Text.Json;

namespace Lattice.Core.Generation;

/// <summary>Reads the optional input validations one sequence-knowledge document declares.</summary>
internal static class SequenceInputValidationReader
{
    private const int MaximumValidations = 4096;

    internal static bool TryReadInputValidations(
        JsonElement element,
        out ImmutableArray<SequenceInputFactValidation> validations,
        out string? error)
    {
        validations = ImmutableArray<SequenceInputFactValidation>.Empty;
        error = null;
        if (element.ValueKind == JsonValueKind.Undefined)
        {
            return true;
        }

        var builder = ImmutableArray.CreateBuilder<SequenceInputFactValidation>(element.GetArrayLength());
        var identifiers = new HashSet<string>(StringComparer.Ordinal);
        var supportedKinds = new HashSet<string>(StringComparer.Ordinal)
        {
            "identifierValue",
            "identifierCollection",
            "uniqueCollection",
            "disjointCollections",
            "arithmeticCollectionReferences",
            "arithmeticValue",
            "arithmeticValueReferences",
            "comparisonValueReferences",
            "arithmeticExpressionReferences",
            "booleanExpressionCollectionReferences",
            "valueExpressionReferences",
            "valueExpressionCollectionReferences",
            "matchingCollections",
            "orderedArithmeticFunctionExpressions",
            "matchingLastNumericFunctionCall",
            "matchingFunctionCall",
            "matchingNumericFunctionCall",
            "semanticCollection",
            "integerValue",
            "ascendingIntegerRange"
        };

        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object ||
                !SequenceKnowledgeJson.HasOnlyProperties(item, "id", "kind", "factId", "valueId", "relatedFactId", "relatedValueId", "additionalFactId", "additionalValueId", "appliesWhenFactId") ||
                !SequenceKnowledgeJson.TryGetString(item, "id", out var id) ||
                !SequenceKnowledgeVocabulary.IsValidIdentifier(id) ||
                !identifiers.Add(id) ||
                !SequenceKnowledgeJson.TryGetString(item, "kind", out var kind) ||
                !supportedKinds.Contains(kind) ||
                !SequenceKnowledgeJson.TryGetString(item, "factId", out var factId) ||
                !SequenceKnowledgeVocabulary.IsValidIdentifier(factId) ||
                !SequenceKnowledgeJson.TryGetString(item, "valueId", out var valueId) ||
                !SequenceKnowledgeVocabulary.IsValidIdentifier(valueId) ||
                !SequenceKnowledgeJson.TryGetOptionalString(item, "relatedFactId", out var relatedFactId) ||
                (relatedFactId is not null && !SequenceKnowledgeVocabulary.IsValidIdentifier(relatedFactId)) ||
                !SequenceKnowledgeJson.TryGetOptionalString(item, "relatedValueId", out var relatedValueId) ||
                (relatedValueId is not null && !SequenceKnowledgeVocabulary.IsValidIdentifier(relatedValueId)) ||
                !SequenceKnowledgeJson.TryGetOptionalString(item, "additionalFactId", out var additionalFactId) ||
                (additionalFactId is not null && !SequenceKnowledgeVocabulary.IsValidIdentifier(additionalFactId)) ||
                !SequenceKnowledgeJson.TryGetOptionalString(item, "additionalValueId", out var additionalValueId) ||
                (additionalValueId is not null && !SequenceKnowledgeVocabulary.IsValidIdentifier(additionalValueId)) ||
                !SequenceKnowledgeJson.TryGetOptionalString(item, "appliesWhenFactId", out var appliesWhenFactId) ||
                (appliesWhenFactId is not null && !SequenceKnowledgeVocabulary.IsValidIdentifier(appliesWhenFactId)))
            {
                error = "Every input validation requires a unique identifier, a supported constraint kind, and valid fact/value references.";
                return false;
            }

            builder.Add(new SequenceInputFactValidation(
                id,
                kind,
                factId,
                valueId,
                relatedFactId,
                relatedValueId,
                additionalFactId,
                additionalValueId)
            {
                AppliesWhenFactId = appliesWhenFactId
            });
        }

        validations = builder.ToImmutable();
        return true;
    }
}
