using System.Text.Json;

namespace Lattice.Core.Tools;

/// <summary>
/// Resolves a small, explicit set of typed fields from the immediately preceding tool result.
/// These values remain external observations and retain the original call provenance.
/// </summary>
public static class ToolObservationReference
{
    private static readonly IReadOnlyDictionary<string, string> Types =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["stdout"] = "text",
            ["stderr"] = "text",
            ["output"] = "text",
            ["status"] = "text",
            ["exitCode"] = "number",
            ["durationSeconds"] = "number",
            ["sourceFile"] = "text",
        };

    public static bool TryGetType(string reference, out string type)
    {
        type = string.Empty;

        if (reference == "previous")
        {
            type = "number";
            return true;
        }

        if (!reference.StartsWith("previous.", StringComparison.Ordinal))
        {
            return false;
        }

        if (!Types.TryGetValue(reference["previous.".Length..], out var resolvedType))
        {
            return false;
        }

        type = resolvedType;
        return true;
    }

    public static bool TryResolve(
        ToolObservation? observation,
        string reference,
        out object? value)
    {
        value = null;

        if (reference == "previous")
        {
            if (!ToolObservationEvidenceParser.TryCreateNumeric(observation, out var numeric))
            {
                return false;
            }

            value = numeric.NumericValue;
            return true;
        }

        if (observation is null ||
            (reference == "previous.sourceFile" &&
             !string.Equals(observation.ToolId, "lattice_pi_test_diagnostics", StringComparison.Ordinal)) ||
            !TryGetType(reference, out var expectedType) ||
            !ToolObservationEvidenceParser.TryCreateStructured(observation, out var structured))
        {
            return false;
        }

        var propertyName = reference["previous.".Length..];
        var matches = structured.Properties
            .Where(property => string.Equals(property.Name, propertyName, StringComparison.Ordinal))
            .Take(2)
            .ToArray();

        if (matches.Length != 1)
        {
            return false;
        }

        var property = matches[0];

        switch (expectedType)
        {
            case "text" when property.Kind == JsonValueKind.String:
            case "word" when property.Kind == JsonValueKind.String:
                value = property.TextValue;
                return value is not null;
            case "number" when property.Kind == JsonValueKind.Number:
                value = property.NumericValue;
                return property.NumericValue.HasValue;
            default:
                return false;
        }
    }
}
