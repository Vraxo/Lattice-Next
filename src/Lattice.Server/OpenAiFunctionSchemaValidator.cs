using System.Collections.Immutable;
using System.Text.Json;
using Lattice.Client;
using Lattice.Core.Context;
using Lattice.Core.Intelligence;
using Lattice.Core.Tools;
using Lattice.Core.Verification;
using Lattice.Runtime;

namespace Lattice.Server;

internal static class OpenAiFunctionSchemaValidator
{
    internal static bool TryGetAdvertisedFunctionName(
        JsonElement tools,
        ToolDescriptor descriptor,
        string argumentsJson,
        out string functionName)
    {
        functionName = string.Empty;

        foreach (var tool in tools.EnumerateArray())
        {
            if (tool.ValueKind != JsonValueKind.Object ||
                !tool.TryGetProperty("type", out var type) ||
                type.ValueKind != JsonValueKind.String ||
                !string.Equals(type.GetString(), "function", StringComparison.OrdinalIgnoreCase) ||
                !tool.TryGetProperty("function", out var function) ||
                function.ValueKind != JsonValueKind.Object ||
                !function.TryGetProperty("name", out var name) ||
                name.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            var candidate = name.GetString();

            if (!string.Equals(candidate, descriptor.Id, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(candidate, descriptor.Name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!function.TryGetProperty("parameters", out var parameters) ||
                !MatchesAdvertisedSchema(parameters, descriptor, argumentsJson))
            {
                return false;
            }

            functionName = candidate!;
            return true;
        }

        return false;
    }

    private static bool MatchesAdvertisedSchema(
        JsonElement schema,
        ToolDescriptor descriptor,
        string argumentsJson)
    {
        if (schema.ValueKind != JsonValueKind.Object ||
            !schema.TryGetProperty("type", out var schemaType) ||
            schemaType.ValueKind != JsonValueKind.String ||
            schemaType.GetString() != "object" ||
            !schema.TryGetProperty("properties", out var properties) ||
            properties.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var requiredNames = new HashSet<string>(StringComparer.Ordinal);

        if (schema.TryGetProperty("required", out var required))
        {
            if (required.ValueKind != JsonValueKind.Array)
            {
                return false;
            }

            foreach (var item in required.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String ||
                    !requiredNames.Add(item.GetString()!))
                {
                    return false;
                }
            }
        }

        foreach (var input in descriptor.Inputs)
        {
            if (!properties.TryGetProperty(input.Name, out var property) ||
                property.ValueKind != JsonValueKind.Object ||
                !property.TryGetProperty("type", out var propertyType) ||
                propertyType.ValueKind != JsonValueKind.String ||
                propertyType.GetString() != GetJsonSchemaType(input.Type) ||
                (input.Required && !requiredNames.Contains(input.Name)))
            {
                return false;
            }
        }

        foreach (var requiredName in requiredNames)
        {
            if (!properties.TryGetProperty(requiredName, out _))
            {
                return false;
            }
        }

        using var arguments = JsonDocument.Parse(argumentsJson);

        if (arguments.RootElement.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        foreach (var argument in arguments.RootElement.EnumerateObject())
        {
            if (!properties.TryGetProperty(argument.Name, out var property) ||
                !property.TryGetProperty("type", out var propertyType) ||
                propertyType.ValueKind != JsonValueKind.String ||
                !MatchesJsonSchemaValue(argument.Value, propertyType.GetString()))
            {
                return false;
            }
        }

        foreach (var requiredName in requiredNames)
        {
            if (!arguments.RootElement.TryGetProperty(requiredName, out _))
            {
                return false;
            }
        }

        return true;
    }

    private static string GetJsonSchemaType(ToolInputType type) =>
        type switch
        {
            ToolInputType.String => "string",
            ToolInputType.Number => "number",
            ToolInputType.Boolean => "boolean",
            _ => string.Empty
        };

    private static bool MatchesJsonSchemaValue(JsonElement value, string? type) =>
        type switch
        {
            "string" => value.ValueKind == JsonValueKind.String,
            "number" => value.ValueKind == JsonValueKind.Number,
            "integer" => value.ValueKind == JsonValueKind.Number &&
                         value.TryGetInt64(out _),
            "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            "object" => value.ValueKind == JsonValueKind.Object,
            "array" => value.ValueKind == JsonValueKind.Array,
            _ => false
        };
}
