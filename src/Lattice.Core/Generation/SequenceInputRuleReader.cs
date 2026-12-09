using System.Collections.Immutable;
using System.Text.Json;

namespace Lattice.Core.Generation;

/// <summary>Reads one sequence-knowledge input rule and the optional semantic collection format it names.</summary>
internal static class SequenceInputRuleReader
{
    internal static bool TryReadInputRules(
        JsonElement element,
        out ImmutableArray<SequenceInputFactRule> inputRules,
        out string? error)
    {
        inputRules = ImmutableArray<SequenceInputFactRule>.Empty;
        error = null;
        if (element.ValueKind == JsonValueKind.Undefined)
        {
            return true;
        }

        var builder = ImmutableArray.CreateBuilder<SequenceInputFactRule>(element.GetArrayLength());
        var identifiers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object ||
                !SequenceKnowledgeJson.HasOnlyProperties(item, "id", "matchTokens", "factId", "valueId", "literalValue", "captures", "followingMatchTokens", "forbiddenFollowingMatchTokens", "searchAllSentences", "requiredAnySequences", "requiredAllSequences", "forbiddenAnySequences", "repeatMatches", "semanticExpressionKind") ||
                !SequenceKnowledgeJson.TryGetString(item, "id", out var id) ||
                !SequenceKnowledgeVocabulary.IsValidIdentifier(id) ||
                !identifiers.Add(id) ||
                !SequenceKnowledgeJson.TryGetStringArray(item, "matchTokens", out var matchTokens) ||
                matchTokens.IsDefaultOrEmpty ||
                matchTokens.Length > 16 ||
                !SequenceKnowledgeJson.TryGetString(item, "factId", out var factId) ||
                !SequenceKnowledgeVocabulary.IsValidIdentifier(factId) ||
                !SequenceKnowledgeJson.TryGetOptionalString(item, "valueId", out var valueId) ||
                (valueId is not null && !SequenceKnowledgeVocabulary.IsValidIdentifier(valueId)) ||
                !SequenceKnowledgeJson.TryGetOptionalString(item, "literalValue", out var literalValue) ||
                (literalValue is not null && (valueId is null || literalValue.Length > 16_384)) ||
                !SequenceKnowledgeJson.TryGetArray(item, "captures", 16, required: false, out var captureElements) ||
                !SequenceKnowledgeJson.TryGetStringArray(item, "followingMatchTokens", out var followingMatchTokens) ||
                followingMatchTokens.Length > 16 ||
                !SequenceKnowledgeJson.TryGetStringArray(item, "forbiddenFollowingMatchTokens", out var forbiddenFollowingMatchTokens) ||
                forbiddenFollowingMatchTokens.Length > 16 ||
                !SequenceKnowledgeJson.TryGetOptionalBoolean(item, "searchAllSentences", out var searchAllSentences) ||
                !SequenceKnowledgeJson.TryGetOptionalBoolean(item, "repeatMatches", out var repeatMatches) ||
                !SequenceKnowledgeJson.TryGetOptionalString(item, "semanticExpressionKind", out var semanticExpressionKind) ||
                !SequenceKnowledgeVocabulary.IsValidSemanticExpressionKind(semanticExpressionKind) ||
                (semanticExpressionKind is not null && valueId is null) ||
                !SequenceKnowledgeJson.TryGetNestedStringArray(item, "requiredAnySequences", out var requiredAnySequences) ||
                requiredAnySequences.Length > 16 ||
                !SequenceKnowledgeJson.TryGetNestedStringArray(item, "requiredAllSequences", out var requiredAllSequences) ||
                requiredAllSequences.Length > 16 ||
                !SequenceKnowledgeJson.TryGetNestedStringArray(item, "forbiddenAnySequences", out var forbiddenAnySequences) ||
                forbiddenAnySequences.Length > 16 ||
                !TryReadInputCaptures(captureElements, out var captures, out error))
            {
                error = "Every input fact rule requires a unique identifier, ordered match tokens, a fact identifier, and an optional value identifier.";
                return false;
            }

            builder.Add(new SequenceInputFactRule(
                id,
                matchTokens,
                factId,
                valueId,
                literalValue,
                captures)
            {
                FollowingMatchTokens = followingMatchTokens,
                ForbiddenFollowingMatchTokens = forbiddenFollowingMatchTokens,
                SearchAllSentences = searchAllSentences,
                RequiredAnySequences = requiredAnySequences,
                RequiredAllSequences = requiredAllSequences,
                ForbiddenAnySequences = forbiddenAnySequences,
                RepeatMatches = repeatMatches,
                SemanticExpressionKind = semanticExpressionKind
            });
        }

        inputRules = builder.ToImmutable();
        return true;
    }

    private static bool TryReadInputCaptures(
        JsonElement element,
        out ImmutableArray<SequenceInputFactCapture> captures,
        out string? error)
    {
        captures = ImmutableArray<SequenceInputFactCapture>.Empty;
        error = null;
        if (element.ValueKind == JsonValueKind.Undefined)
        {
            return true;
        }

        var builder = ImmutableArray.CreateBuilder<SequenceInputFactCapture>(element.GetArrayLength());
        var identifiers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object ||
                !SequenceKnowledgeJson.HasOnlyProperties(item, "factId", "valueId", "startAfterTokens", "startAfterSequences", "stopBeforeTokens", "stopBeforeSequences", "literalValue", "collectionDelimiter", "collectionFieldDelimiter", "collectionFieldIndex", "collectionTemplate", "semanticCollectionFormat", "trimPrefixTokens", "trimSuffixCharacters", "collectionDelimiters", "collectionItemSeparator", "preserveRawValue", "numericOffset", "semanticExpressionKind", "optionalExpression") ||
                !SequenceKnowledgeJson.TryGetString(item, "factId", out var factId) ||
                !SequenceKnowledgeVocabulary.IsValidIdentifier(factId) ||
                !SequenceKnowledgeJson.TryGetString(item, "valueId", out var valueId) ||
                !SequenceKnowledgeVocabulary.IsValidIdentifier(valueId) ||
                !identifiers.Add($"{factId}.{valueId}") ||
                !SequenceKnowledgeJson.TryGetStringArray(item, "startAfterTokens", out var startAfterTokens) ||
                startAfterTokens.Length > 16 ||
                !SequenceKnowledgeJson.TryGetNestedStringArray(item, "startAfterSequences", out var startAfterSequences) ||
                startAfterSequences.Length > 16 ||
                (startAfterTokens.Length > 0 && startAfterSequences.Length > 0) ||
                !SequenceKnowledgeJson.TryGetStringArray(item, "stopBeforeTokens", out var stopBeforeTokens) ||
                stopBeforeTokens.Length > 16 ||
                !SequenceKnowledgeJson.TryGetOptionalString(item, "literalValue", out var literalValue) ||
                (literalValue is not null && literalValue.Length > 16_384) ||
                !SequenceKnowledgeJson.TryGetOptionalString(item, "collectionDelimiter", out var collectionDelimiter) ||
                (collectionDelimiter is not null && collectionDelimiter.Length > 32) ||
                !SequenceKnowledgeJson.TryGetOptionalString(item, "collectionItemSeparator", out var collectionItemSeparator) ||
                (collectionItemSeparator is not null && collectionItemSeparator.Length > 32) ||
                !SequenceKnowledgeJson.TryGetStringArray(item, "collectionDelimiters", out var collectionDelimiters) ||
                collectionDelimiters.Length > 16 ||
                (collectionDelimiter is not null && !collectionDelimiters.IsDefaultOrEmpty) ||
                !SequenceKnowledgeJson.TryGetOptionalString(item, "collectionFieldDelimiter", out var collectionFieldDelimiter) ||
                (collectionFieldDelimiter is not null && collectionFieldDelimiter.Length > 32) ||
                !SequenceKnowledgeJson.TryGetOptionalInt32(item, "collectionFieldIndex", out var collectionFieldIndex) ||
                !SequenceKnowledgeJson.TryGetOptionalString(item, "collectionTemplate", out var collectionTemplate) ||
                (collectionTemplate is not null &&
                    (collectionTemplate.Length > 256 ||
                     !collectionTemplate.Contains("{0}", StringComparison.Ordinal) ||
                     !collectionTemplate.Contains("{1}", StringComparison.Ordinal))) ||
                !TryReadOptionalSemanticCollectionFormat(item, out var semanticCollectionFormat) ||
                !SequenceKnowledgeJson.TryGetNestedStringArray(item, "stopBeforeSequences", out var stopBeforeSequences) ||
                !SequenceKnowledgeJson.TryGetStringArray(item, "trimPrefixTokens", out var trimPrefixTokens) ||
                !SequenceKnowledgeJson.TryGetOptionalString(item, "trimSuffixCharacters", out var trimSuffixCharacters) ||
                !SequenceKnowledgeJson.TryGetOptionalBoolean(item, "preserveRawValue", out var preserveRawValue) ||
                !SequenceKnowledgeJson.TryGetOptionalBoolean(item, "optionalExpression", out var optionalExpression) ||
                !SequenceKnowledgeJson.TryGetOptionalString(item, "semanticExpressionKind", out var semanticExpressionKind) ||
                !SequenceKnowledgeVocabulary.IsValidSemanticExpressionKind(semanticExpressionKind) ||
                !SequenceKnowledgeJson.TryGetOptionalInt32(item, "numericOffset", out var numericOffset) ||
                (semanticExpressionKind is not null && numericOffset is not null && numericOffset.Value != 0) ||
                (collectionItemSeparator is not null && collectionDelimiter is null && collectionDelimiters.IsDefaultOrEmpty) ||
                ((collectionFieldIndex is not null || collectionTemplate is not null) &&
                    ((collectionDelimiter is null && collectionDelimiters.IsDefaultOrEmpty) ||
                     collectionFieldDelimiter is null)) ||
                (collectionFieldDelimiter is not null &&
                    collectionFieldIndex is null && collectionTemplate is null) ||
                (collectionTemplate is not null && collectionFieldIndex is not null) ||
                (semanticCollectionFormat is not null &&
                    (!preserveRawValue ||
                     literalValue is not null ||
                     collectionDelimiter is not null ||
                     !collectionDelimiters.IsDefaultOrEmpty ||
                     collectionItemSeparator is not null ||
                     collectionFieldDelimiter is not null ||
                     collectionFieldIndex is not null ||
                     collectionTemplate is not null ||
                     semanticExpressionKind is not null ||
                     (numericOffset is not null && numericOffset.Value != 0))))
            {
                error = "Every input capture requires a unique fact/value pair and valid optional start, stop, and literal data.";
                return false;
            }

            builder.Add(new SequenceInputFactCapture(
                factId,
                valueId,
                startAfterTokens,
                stopBeforeTokens,
                literalValue)
            {
                CollectionDelimiter = collectionDelimiter,
                CollectionDelimiters = collectionDelimiters,
                StartAfterSequences = startAfterSequences,
                StopBeforeSequences = stopBeforeSequences,
                CollectionFieldDelimiter = collectionFieldDelimiter,
                CollectionFieldIndex = collectionFieldIndex,
                CollectionTemplate = collectionTemplate,
                SemanticCollectionFormat = semanticCollectionFormat,
                TrimPrefixTokens = trimPrefixTokens,
                TrimSuffixCharacters = trimSuffixCharacters ?? string.Empty,
                PreserveRawValue = preserveRawValue,
                SemanticExpressionKind = semanticExpressionKind,
                NumericOffset = numericOffset ?? 0,
                CollectionItemSeparator = collectionItemSeparator,
                OptionalExpression = optionalExpression
            });
        }

        captures = builder.ToImmutable();
        return true;
    }

    private static bool TryReadOptionalSemanticCollectionFormat(
        JsonElement capture,
        out SemanticCollectionInputFormat? format)
    {
        format = null;
        if (!capture.TryGetProperty("semanticCollectionFormat", out var property))
        {
            return true;
        }

        if (property.ValueKind != JsonValueKind.Object ||
            !SequenceKnowledgeJson.HasOnlyProperties(property, "openingDelimiter", "closingDelimiter", "itemSeparator", "itemFormats") ||
            !SequenceKnowledgeJson.TryGetString(property, "openingDelimiter", out var openingDelimiter) ||
            !SequenceKnowledgeVocabulary.IsValidDelimiter(openingDelimiter) ||
            string.IsNullOrWhiteSpace(openingDelimiter) ||
            !SequenceKnowledgeJson.TryGetString(property, "closingDelimiter", out var closingDelimiter) ||
            !SequenceKnowledgeVocabulary.IsValidDelimiter(closingDelimiter) ||
            string.IsNullOrWhiteSpace(closingDelimiter) ||
            !SequenceKnowledgeJson.TryGetString(property, "itemSeparator", out var itemSeparator) ||
            !SequenceKnowledgeVocabulary.IsValidDelimiter(itemSeparator) ||
            string.IsNullOrWhiteSpace(itemSeparator) ||
            !SequenceKnowledgeJson.TryGetArray(property, "itemFormats", 16, required: true, out var itemElements) ||
            itemElements.GetArrayLength() == 0)
        {
            return false;
        }

        var itemFormats = ImmutableArray.CreateBuilder<SemanticCollectionInputItemFormat>(itemElements.GetArrayLength());
        var formatKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var itemElement in itemElements.EnumerateArray())
        {
            if (itemElement.ValueKind != JsonValueKind.Object ||
                !SequenceKnowledgeJson.HasOnlyProperties(itemElement, "kind", "openingDelimiter", "closingDelimiter", "escapes") ||
                !SequenceKnowledgeJson.TryGetString(itemElement, "kind", out var kindText) ||
                !SequenceKnowledgeJson.TryGetOptionalString(itemElement, "openingDelimiter", out var itemOpeningDelimiter) ||
                !SequenceKnowledgeJson.TryGetOptionalString(itemElement, "closingDelimiter", out var itemClosingDelimiter) ||
                !SequenceKnowledgeJson.TryGetArray(itemElement, "escapes", 16, required: true, out var escapeElements))
            {
                return false;
            }

            var kind = kindText switch
            {
                "number" => SemanticCollectionItemKind.Number,
                "text" => SemanticCollectionItemKind.Text,
                _ => (SemanticCollectionItemKind?)null
            };
            var itemOpen = itemOpeningDelimiter ?? string.Empty;
            var itemClose = itemClosingDelimiter ?? string.Empty;
            if (kind is null ||
                (kind == SemanticCollectionItemKind.Number &&
                    (itemOpen.Length != 0 || itemClose.Length != 0 || escapeElements.GetArrayLength() != 0)) ||
                (kind == SemanticCollectionItemKind.Text &&
                    (itemOpen.Length == 0 || itemClose.Length == 0 ||
                     itemOpen.Length > SequenceKnowledgeVocabulary.MaximumDelimiterLength || itemClose.Length > SequenceKnowledgeVocabulary.MaximumDelimiterLength)) ||
                !formatKeys.Add($"{kindText}\0{itemOpen}\0{itemClose}"))
            {
                return false;
            }

            var escapes = ImmutableArray.CreateBuilder<SemanticCollectionInputEscape>(escapeElements.GetArrayLength());
            var escapeSequences = new HashSet<string>(StringComparer.Ordinal);
            foreach (var escapeElement in escapeElements.EnumerateArray())
            {
                if (escapeElement.ValueKind != JsonValueKind.Object ||
                    !SequenceKnowledgeJson.HasOnlyProperties(escapeElement, "sequence", "value") ||
                    !SequenceKnowledgeJson.TryGetString(escapeElement, "sequence", out var sequence) ||
                    sequence.Length > 16 ||
                    !SequenceKnowledgeJson.TryGetString(escapeElement, "value", out var value) ||
                    value.Length > 16 ||
                    !escapeSequences.Add(sequence))
                {
                    return false;
                }

                escapes.Add(new SemanticCollectionInputEscape(sequence, value));
            }

            if (kind == SemanticCollectionItemKind.Text &&
                escapes.Any(escape => escape.Sequence.Length == 0))
            {
                return false;
            }

            itemFormats.Add(new SemanticCollectionInputItemFormat(
                kind.Value,
                itemOpen,
                itemClose,
                escapes.ToImmutable()));
        }

        format = new SemanticCollectionInputFormat(
            openingDelimiter,
            closingDelimiter,
            itemSeparator,
            itemFormats.ToImmutable());
        return true;
    }
}
