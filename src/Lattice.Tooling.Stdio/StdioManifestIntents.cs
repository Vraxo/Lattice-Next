using System.Collections.Immutable;
using System.Text.Json;
using System.Text.RegularExpressions;
using Lattice.Core.Tools;
using static Lattice.Tooling.Stdio.StdioManifestJson;

namespace Lattice.Tooling.Stdio;

/// <summary>Reads the intent patterns, the response cases of each intent, and the argument bindings those cases name.</summary>
internal static class StdioManifestIntents
{
    internal static bool TryGetIntents(
        JsonElement root,
        ImmutableArray<ToolInputDescriptor> inputs,
        out ImmutableArray<ToolIntentDefinition> intents)
    {
        intents = ImmutableArray<ToolIntentDefinition>.Empty;

        if (!root.TryGetProperty("intents", out var value))
        {
            return true;
        }

        if (value.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var inputsByName = inputs.ToDictionary(input => input.Name, StringComparer.Ordinal);
        var inputNames = inputsByName.Keys.ToHashSet(StringComparer.Ordinal);
        var requiredInputNames = inputs
            .Where(input => input.Required)
            .Select(input => input.Name)
            .ToHashSet(StringComparer.Ordinal);
        var parsed = ImmutableArray.CreateBuilder<ToolIntentDefinition>();

        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object ||
                !HasOnlyProperties(item, "pattern", "arguments", "response", "responseCases") ||
                !TryGetString(item, "pattern", out var pattern) ||
                !TryGetString(item, "response", out var response) ||
                !item.TryGetProperty("arguments", out var argumentValues) ||
                argumentValues.ValueKind != JsonValueKind.Object ||
                !StdioToolIntentPatternParser.TryGetPatternSlots(pattern!, out var slots))
            {
                return false;
            }

            var argumentBindings = ImmutableDictionary.CreateBuilder<string, ToolIntentBinding>(StringComparer.Ordinal);

            foreach (var argument in argumentValues.EnumerateObject())
            {
                if (!inputNames.Contains(argument.Name) ||
                    argumentBindings.ContainsKey(argument.Name))
                {
                    return false;
                }

                if (argument.Value.ValueKind == JsonValueKind.String)
                {
                    var text = argument.Value.GetString();

                    if (string.IsNullOrWhiteSpace(text))
                    {
                        return false;
                    }

                    if (text.StartsWith("$", StringComparison.Ordinal))
                    {
                        var reference = text[1..];

                        var referenceType = ToolObservationReference.TryGetType(reference, out var previousType)
                            ? previousType
                            : slots.TryGetValue(reference, out var slotType)
                                ? slotType
                                : null;

                        if (referenceType is null ||
                            !StdioToolIntentPatternParser.MatchesIntentSlotType(inputsByName[argument.Name].Type, referenceType))
                        {
                            return false;
                        }

                        argumentBindings.Add(
                            argument.Name,
                            new ToolIntentBinding(reference, null));
                        continue;
                    }
                }

                if (argument.Value.ValueKind is not (
                    JsonValueKind.String or
                    JsonValueKind.Number or
                    JsonValueKind.True or
                    JsonValueKind.False))
                {
                    return false;
                }

                var constantType = argument.Value.ValueKind switch
                {
                    JsonValueKind.String => ToolInputType.String,
                    JsonValueKind.Number => ToolInputType.Number,
                    JsonValueKind.True or JsonValueKind.False => ToolInputType.Boolean,
                    _ => (ToolInputType?)null
                };

                if (constantType is null ||
                    constantType != inputsByName[argument.Name].Type ||
                    (constantType == ToolInputType.Number && !argument.Value.TryGetDecimal(out _)))
                {
                    return false;
                }

                argumentBindings.Add(
                    argument.Name,
                    new ToolIntentBinding(null, argument.Value.Clone()));
            }

            if (!requiredInputNames.IsSubsetOf(argumentBindings.Keys) ||
                !StdioToolIntentPatternParser.TryValidateResponseTemplate(response!, argumentBindings.Keys) ||
                !TryGetResponseCases(item, argumentBindings.Keys, out var responseCases))
            {
                return false;
            }

            parsed.Add(new ToolIntentDefinition(
                pattern!,
                argumentBindings.ToImmutable(),
                response!)
            {
                ResponseCases = responseCases
            });
        }

        intents = parsed.ToImmutable();
        return true;
    }


    private static bool TryGetResponseCases(
        JsonElement intent,
        IEnumerable<string> argumentNames,
        out ImmutableArray<ToolIntentResponseCase> responseCases)
    {
        responseCases = ImmutableArray<ToolIntentResponseCase>.Empty;

        if (!intent.TryGetProperty("responseCases", out var value))
        {
            return true;
        }

        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > 16)
        {
            return false;
        }

        var parsed = ImmutableArray.CreateBuilder<ToolIntentResponseCase>();
        var signatures = new HashSet<string>(StringComparer.Ordinal);

        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object ||
                !HasOnlyProperties(item, "when", "response") ||
                !item.TryGetProperty("when", out var when) ||
                when.ValueKind != JsonValueKind.Object ||
                when.EnumerateObject().Count() is < 1 or > 8 ||
                !TryGetString(item, "response", out var response) ||
                !StdioToolIntentPatternParser.TryValidateResponseTemplate(response!, argumentNames))
            {
                return false;
            }

            var conditions = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);

            foreach (var condition in when.EnumerateObject())
            {
                if (!Regex.IsMatch(
                        condition.Name,
                        "^[A-Za-z][A-Za-z0-9_]*$",
                        RegexOptions.CultureInvariant) ||
                    condition.Name.Length > 128 ||
                    condition.Value.ValueKind != JsonValueKind.String)
                {
                    return false;
                }

                var expectedValue = condition.Value.GetString();

                if (string.IsNullOrWhiteSpace(expectedValue) ||
                    expectedValue.Length > 128 ||
                    conditions.ContainsKey(condition.Name))
                {
                    return false;
                }

                conditions.Add(condition.Name, expectedValue);
            }

            var signature = string.Join(
                "\u001f",
                conditions
                    .OrderBy(condition => condition.Key, StringComparer.Ordinal)
                    .Select(condition =>
                        $"{condition.Key.Length}:{condition.Key}{condition.Value.Length}:{condition.Value}"));

            if (!signatures.Add(signature))
            {
                return false;
            }

            parsed.Add(new ToolIntentResponseCase(
                conditions.ToImmutable(),
                response!));
        }

        responseCases = parsed.ToImmutable();
        return true;
    }
}
