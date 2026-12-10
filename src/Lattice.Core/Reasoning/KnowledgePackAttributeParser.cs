using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using Lattice.Core.Semantics;

namespace Lattice.Core.Reasoning;

internal static class KnowledgePackAttributeParser
{
    private const int MaximumAttributes = 500;

    internal static bool TryParseAttributes(
        JsonElement element,
        string packId,
        out ImmutableArray<KnowledgeAttribute> attributes,
        out string? error)
    {
        attributes = ImmutableArray<KnowledgeAttribute>.Empty;
        error = null;

        if (element.ValueKind != JsonValueKind.Array)
        {
            error = "Pack attributes must be an array.";
            return false;
        }

        var items = element.EnumerateArray().ToArray();

        if (items.Length > MaximumAttributes)
        {
            error = $"A pack can contain at most {MaximumAttributes} typed attributes.";
            return false;
        }

        var parsed = ImmutableArray.CreateBuilder<KnowledgeAttribute>(items.Length);

        foreach (var item in items)
        {
            JsonElement summaryElement = default;
            JsonElement candidateElement = default;
            JsonElement requiresFreshnessElement = default;
            JsonElement freshUntilElement = default;
            var hasSummary = item.ValueKind == JsonValueKind.Object &&
                item.TryGetProperty("summary", out summaryElement);
            var hasCandidate = item.ValueKind == JsonValueKind.Object &&
                item.TryGetProperty("candidate", out candidateElement);
            var hasRequiresFreshness = item.ValueKind == JsonValueKind.Object &&
                item.TryGetProperty("requiresFreshness", out requiresFreshnessElement);
            var hasFreshUntil = item.ValueKind == JsonValueKind.Object &&
                item.TryGetProperty("freshUntil", out freshUntilElement);
            DateTimeOffset? freshUntil = null;

            if (hasFreshUntil)
            {
                if (freshUntilElement.ValueKind != JsonValueKind.String ||
                    !DateTimeOffset.TryParse(
                        freshUntilElement.GetString(),
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                        out var parsedFreshUntil))
                {
                    error = "A typed attribute freshUntil value must be a valid timestamp.";
                    return false;
                }

                freshUntil = parsedFreshUntil;
            }

            if (item.ValueKind != JsonValueKind.Object ||
                !HasOnlyProperties(item, "subject", "name", "value", "sourceText", "summary", "candidate", "requiresFreshness", "freshUntil") ||
                (hasSummary && summaryElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) ||
                (hasCandidate && candidateElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) ||
                (hasRequiresFreshness && requiresFreshnessElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) ||
                !KnowledgeAttributeValueParser.TryGetString(item, "subject", out var subject) ||
                !KnowledgeAttributeValueParser.TryGetString(item, "name", out var name) ||
                !KnowledgeAttributeValueParser.TryGetString(item, "sourceText", out var sourceText) ||
                string.IsNullOrWhiteSpace(subject) ||
                string.IsNullOrWhiteSpace(name) ||
                string.IsNullOrWhiteSpace(sourceText) ||
                !item.TryGetProperty("value", out var valueElement) ||
                !KnowledgeAttributeValueParser.TryParseAttributeValue(valueElement, out var value))
            {
                error = "Every typed attribute must contain non-empty subject, name, and sourceText strings plus a supported typed value; optional summary, requiresFreshness, and freshUntil metadata must be valid.";
                return false;
            }

            parsed.Add(new KnowledgeAttribute(
                new SemanticIdentifier(subject),
                new SemanticIdentifier(name),
                value!,
                sourceText,
                KnowledgeSourceKind.ImportedClaim,
                SourceId: packId)
            {
                IncludeInSummary = hasSummary && summaryElement.GetBoolean(),
                IsObjectiveCandidate = !hasCandidate || candidateElement.GetBoolean(),
                RequiresFreshness = (hasRequiresFreshness && requiresFreshnessElement.GetBoolean()) || hasFreshUntil,
                FreshUntil = freshUntil
            });
        }

        attributes = parsed.ToImmutable();
        return true;
    }

    private static bool HasOnlyProperties(JsonElement element, params string[] allowed)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var names = element.EnumerateObject().Select(property => property.Name).ToArray();
        return names.Distinct(StringComparer.Ordinal).Count() == names.Length &&
            names.All(name => allowed.Contains(name, StringComparer.Ordinal));
    }
}
