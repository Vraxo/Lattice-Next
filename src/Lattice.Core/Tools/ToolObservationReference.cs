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
            ["truncated"] = "boolean",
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
             !string.Equals(observation.ToolId, "lattice_pi_test_diagnostics", StringComparison.Ordinal) &&
             !string.Equals(observation.ToolId, "lattice_pi_workspace", StringComparison.Ordinal)) ||
            !TryGetType(reference, out var expectedType) ||
            !ToolObservationEvidenceParser.TryCreateStructured(observation, out var structured))
        {
            return false;
        }

        if (reference == "previous.sourceFile")
        {
            var statuses = structured.Properties
                .Where(property => string.Equals(property.Name, "status", StringComparison.Ordinal))
                .Take(2)
                .ToArray();

            if (statuses.Length != 1 || statuses[0].Kind != JsonValueKind.String)
            {
                return false;
            }

            var isDiagnosticResult =
                string.Equals(observation.ToolId, "lattice_pi_test_diagnostics", StringComparison.Ordinal) &&
                string.Equals(statuses[0].TextValue, "diagnosed", StringComparison.Ordinal);

            var isWorkspaceReadResult =
                string.Equals(observation.ToolId, "lattice_pi_workspace", StringComparison.Ordinal) &&
                string.Equals(statuses[0].TextValue, "completed", StringComparison.Ordinal) &&
                structured.Properties.Any(property =>
                    string.Equals(property.Name, "operation", StringComparison.Ordinal) &&
                    property.Kind == JsonValueKind.String &&
                    string.Equals(property.TextValue, "read", StringComparison.Ordinal)) &&
                structured.Properties.Any(property =>
                    string.Equals(property.Name, "truncated", StringComparison.Ordinal) &&
                    property.Kind == JsonValueKind.False);

            if (!isDiagnosticResult && !isWorkspaceReadResult)
            {
                return false;
            }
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
                if (property.TextValue is null ||
                    (reference == "previous.sourceFile" &&
                     !IsSafeWorkspaceRelativePath(property.TextValue)))
                {
                    return false;
                }

                value = property.TextValue;
                return true;
            case "number" when property.Kind == JsonValueKind.Number:
                value = property.NumericValue;
                return property.NumericValue.HasValue;
            case "boolean" when property.Kind is JsonValueKind.True or JsonValueKind.False:
                value = property.BooleanValue;
                return property.BooleanValue.HasValue;
            default:
                return false;
        }
    }

    private static bool IsSafeWorkspaceRelativePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) ||
            path.Length > 4096 ||
            path.StartsWith("/", StringComparison.Ordinal) ||
            path.StartsWith("\\", StringComparison.Ordinal) ||
            path.Contains(':') ||
            path.Any(char.IsControl))
        {
            return false;
        }

        var segments = path.Split(
            new[] { '/', '\\' },
            StringSplitOptions.RemoveEmptyEntries);

        return segments.Length > 0 &&
            segments.All(segment => segment != "." && segment != "..");
    }
}
