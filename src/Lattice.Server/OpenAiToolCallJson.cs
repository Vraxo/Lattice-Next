using System.Text.Json;

namespace Lattice.Server;

/// <summary>
/// Reads function tool calls out of assistant tool-call history JSON and compares supplied
/// function arguments against the arguments a manifest intent declared, structurally rather
/// than as raw text.
/// </summary>
internal static class OpenAiToolCallJson
{
    internal static bool TryReadFunctionToolCall(
        JsonElement element,
        out ParsedOpenAiFunctionToolCall? call)
    {
        call = null;

        if (element.ValueKind != JsonValueKind.Object ||
            !element.TryGetProperty("id", out var id) ||
            id.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(id.GetString()) ||
            !element.TryGetProperty("type", out var type) ||
            type.ValueKind != JsonValueKind.String ||
            !string.Equals(type.GetString(), "function", StringComparison.OrdinalIgnoreCase) ||
            !element.TryGetProperty("function", out var function) ||
            function.ValueKind != JsonValueKind.Object ||
            !function.TryGetProperty("name", out var name) ||
            name.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(name.GetString()) ||
            !function.TryGetProperty("arguments", out var arguments) ||
            arguments.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(arguments.GetString()))
        {
            return false;
        }

        call = new ParsedOpenAiFunctionToolCall(
            id.GetString()!,
            name.GetString()!,
            arguments.GetString()!);
        return true;
    }

    internal static bool JsonArgumentsMatch(string expectedJson, string suppliedJson)
    {
        try
        {
            using var expected = JsonDocument.Parse(expectedJson);
            using var supplied = JsonDocument.Parse(suppliedJson);
            return JsonValuesEqual(expected.RootElement, supplied.RootElement);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool JsonValuesEqual(JsonElement left, JsonElement right)
    {
        if (left.ValueKind != right.ValueKind)
        {
            return false;
        }

        switch (left.ValueKind)
        {
            case JsonValueKind.Object:
            {
                var leftProperties = left.EnumerateObject()
                    .OrderBy(property => property.Name, StringComparer.Ordinal)
                    .ToArray();
                var rightProperties = right.EnumerateObject()
                    .OrderBy(property => property.Name, StringComparer.Ordinal)
                    .ToArray();

                return leftProperties.Length == rightProperties.Length &&
                    leftProperties.Zip(rightProperties).All(pair =>
                        string.Equals(pair.First.Name, pair.Second.Name, StringComparison.Ordinal) &&
                        JsonValuesEqual(pair.First.Value, pair.Second.Value));
            }

            case JsonValueKind.Array:
            {
                var leftItems = left.EnumerateArray().ToArray();
                var rightItems = right.EnumerateArray().ToArray();

                return leftItems.Length == rightItems.Length &&
                    leftItems.Zip(rightItems).All(pair =>
                        JsonValuesEqual(pair.First, pair.Second));
            }

            case JsonValueKind.String:
                return string.Equals(left.GetString(), right.GetString(), StringComparison.Ordinal);

            case JsonValueKind.Number:
                return left.TryGetDecimal(out var leftDecimal) &&
                    right.TryGetDecimal(out var rightDecimal) &&
                    leftDecimal == rightDecimal;

            case JsonValueKind.True:
            case JsonValueKind.False:
            case JsonValueKind.Null:
            case JsonValueKind.Undefined:
                return true;

            default:
                return false;
        }
    }
}
