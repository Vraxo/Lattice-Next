using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Lattice.Core.Tools;

namespace Lattice.Core.Intelligence;

/// <summary>Formats a tool observation into the intent's response template, including per-case templates.</summary>
internal static class ToolResponseFormatter
{
    private const int MaximumResponseCaseObservationLength = 16_384;

    internal static string FormatResponse(
        ToolIntentDefinition definition,
        IReadOnlyDictionary<string, object?> arguments,
        ToolObservation observation)
    {
        var values = arguments.ToDictionary(
            pair => pair.Key,
            pair => FormatValue(pair.Value),
            StringComparer.Ordinal);
        values["result"] = FormatObservation(observation.Content);
        var responseTemplate = SelectResponseTemplate(definition, observation.Content);

        return Regex.Replace(
            responseTemplate,
            @"\{(?<name>[A-Za-z][A-Za-z0-9_]*)\}",
            match => values.TryGetValue(match.Groups["name"].Value, out var value)
                ? value
                : match.Value,
            RegexOptions.CultureInvariant);
    }

    private static string SelectResponseTemplate(
        ToolIntentDefinition definition,
        string observationContent)
    {
        if (definition.ResponseCases.IsDefaultOrEmpty ||
            observationContent.Length > MaximumResponseCaseObservationLength)
        {
            return definition.ResponseTemplate;
        }

        try
        {
            using var document = JsonDocument.Parse(
                observationContent,
                new JsonDocumentOptions { MaxDepth = 4 });

            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return definition.ResponseTemplate;
            }

            var matchingCases = definition.ResponseCases
                .Where(responseCase => responseCase.Conditions.All(condition =>
                    TryGetScalarValue(
                        document.RootElement,
                        condition.Key,
                        out var actualValue) &&
                    string.Equals(actualValue, condition.Value, StringComparison.Ordinal)))
                .ToArray();

            if (matchingCases.Length == 0)
            {
                return definition.ResponseTemplate;
            }

            var specificity = matchingCases.Max(responseCase => responseCase.Conditions.Count);
            var mostSpecific = matchingCases
                .Where(responseCase => responseCase.Conditions.Count == specificity)
                .ToArray();

            return mostSpecific.Length == 1
                ? mostSpecific[0].ResponseTemplate
                : definition.ResponseTemplate;
        }
        catch (JsonException)
        {
            return definition.ResponseTemplate;
        }
    }

    private static bool TryGetScalarValue(
        JsonElement observation,
        string propertyName,
        out string value)
    {
        value = string.Empty;

        var matches = observation.EnumerateObject()
            .Where(property => string.Equals(property.Name, propertyName, StringComparison.Ordinal))
            .Take(2)
            .ToArray();

        if (matches.Length != 1)
        {
            return false;
        }

        var property = matches[0].Value;

        switch (property.ValueKind)
        {
            case JsonValueKind.String:
                value = property.GetString() ?? string.Empty;
                return true;
            case JsonValueKind.Number:
                value = property.GetRawText();
                return true;
            case JsonValueKind.True:
                value = "true";
                return true;
            case JsonValueKind.False:
                value = "false";
                return true;
            default:
                return false;
        }
    }

    private static string FormatObservation(string content)
    {
        try
        {
            using var document = JsonDocument.Parse(content);
            var value = document.RootElement;

            return value.ValueKind switch
            {
                JsonValueKind.Number when value.TryGetDecimal(out var number) => FormatValue(number),
                JsonValueKind.String => value.GetString() ?? string.Empty,
                _ => content
            };
        }
        catch (JsonException)
        {
            return content;
        }
    }

    private static string FormatValue(object? value) =>
        value switch
        {
            decimal number => number.ToString("0.############################", CultureInfo.InvariantCulture),
            null => string.Empty,
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty
        };
}
