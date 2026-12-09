using System.Collections.Immutable;
using System.Text.Json;

namespace Lattice.Core.Generation;

/// <summary>The strict JSON accessors the sequence-knowledge readers share.</summary>
internal static class SequenceKnowledgeJson
{
    internal const int MaximumArrayItems = 128;

    internal static bool TryGetNestedStringArray(
        JsonElement element,
        string name,
        out ImmutableArray<ImmutableArray<string>> values)
    {
        values = ImmutableArray<ImmutableArray<string>>.Empty;
        if (!element.TryGetProperty(name, out var property))
        {
            return true;
        }

        if (property.ValueKind != JsonValueKind.Array || property.GetArrayLength() > 16)
        {
            return false;
        }

        var builder = ImmutableArray.CreateBuilder<ImmutableArray<string>>(property.GetArrayLength());
        foreach (var item in property.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Array || item.GetArrayLength() is 0 or > 16)
            {
                return false;
            }

            var sequence = ImmutableArray.CreateBuilder<string>(item.GetArrayLength());
            foreach (var token in item.EnumerateArray())
            {
                if (token.ValueKind != JsonValueKind.String ||
                    !SequenceKnowledgeVocabulary.IsValidIdentifier(token.GetString() ?? string.Empty))
                {
                    return false;
                }

                sequence.Add(token.GetString()!);
            }

            builder.Add(sequence.ToImmutable());
        }

        values = builder.ToImmutable();
        return true;
    }

    internal static bool TryGetOptionalInt32(
        JsonElement element,
        string name,
        out int? value)
    {
        value = null;
        if (!element.TryGetProperty(name, out var property))
        {
            return true;
        }

        if (property.ValueKind != JsonValueKind.Number ||
            !property.TryGetInt32(out var parsed) ||
            parsed is < 0 or > 16)
        {
            return false;
        }

        value = parsed;
        return true;
    }

    internal static bool HasOnlyProperties(JsonElement element, params string[] allowedNames)
    {
        var allowed = allowedNames.ToHashSet(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!allowed.Contains(property.Name) || !seen.Add(property.Name))
            {
                return false;
            }
        }

        return true;
    }

    internal static bool TryGetArray(
        JsonElement element,
        string name,
        int maximumLength,
        bool required,
        out JsonElement value)
    {
        value = default;
        if (!element.TryGetProperty(name, out value))
        {
            return !required;
        }

        return value.ValueKind == JsonValueKind.Array &&
            value.GetArrayLength() <= maximumLength;
    }

    internal static bool TryGetInt32(JsonElement element, string name, out int value)
    {
        value = 0;
        return element.TryGetProperty(name, out var property) &&
            property.ValueKind == JsonValueKind.Number &&
            property.TryGetInt32(out value);
    }

    internal static bool TryGetString(JsonElement element, string name, out string value)
    {
        value = string.Empty;
        if (!element.TryGetProperty(name, out var property) ||
            property.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        value = property.GetString() ?? string.Empty;
        return true;
    }

    internal static bool TryGetOptionalBoolean(JsonElement element, string name, out bool value)
    {
        value = false;
        if (!element.TryGetProperty(name, out var property))
        {
            return true;
        }

        if (property.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return false;
        }

        value = property.GetBoolean();
        return true;
    }

    internal static bool TryGetOptionalString(
        JsonElement element,
        string name,
        out string? value)
    {
        value = null;
        if (!element.TryGetProperty(name, out var property))
        {
            return true;
        }

        if (property.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        value = property.GetString();
        return !string.IsNullOrWhiteSpace(value);
    }

    internal static bool TryGetStringArray(
        JsonElement element,
        string name,
        out ImmutableArray<string> values)
    {
        values = ImmutableArray<string>.Empty;
        if (!element.TryGetProperty(name, out var property))
        {
            return true;
        }

        if (property.ValueKind != JsonValueKind.Array ||
            property.GetArrayLength() > MaximumArrayItems)
        {
            return false;
        }

        var builder = ImmutableArray.CreateBuilder<string>(property.GetArrayLength());
        foreach (var item in property.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                return false;
            }

            var value = item.GetString();
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            if (name == "collectionDelimiters")
            {
                if (value.Length > SequenceKnowledgeVocabulary.MaximumDelimiterLength ||
                    value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length == 0 ||
                    value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(token =>
                        !SequenceKnowledgeVocabulary.IsValidIdentifier(token) && !token.All(char.IsPunctuation)))
                {
                    return false;
                }
            }
            else if (!SequenceKnowledgeVocabulary.IsValidIdentifier(value) &&
                !(name == "matchTokens" && value is "+" or "-" or "*" or "/" or "==" or "!=" or "<" or ">" or "<=" or ">="))
            {
                return false;
            }

            builder.Add(value);
        }

        values = builder.ToImmutable();
        return true;
    }
}
