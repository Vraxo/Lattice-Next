using System.Collections.Immutable;
using System.Text.Json;
using Lattice.Core.Tools;

namespace Lattice.Tooling.Stdio;

/// <summary>
/// Reads the observation bindings section of a stdio tool manifest.
/// </summary>
internal static class StdioManifestObservationBindings
{
    internal static bool TryGetObservationBindings(
        JsonElement root,
        out ImmutableArray<ToolObservationBinding> bindings)
    {
        bindings = ImmutableArray<ToolObservationBinding>.Empty;

        if (!root.TryGetProperty("observationBindings", out var value))
        {
            return true;
        }

        if (value.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var parsed = ImmutableArray.CreateBuilder<ToolObservationBinding>();
        var properties = new HashSet<string>(StringComparer.Ordinal);

        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object ||
                !StdioManifestJson.HasOnlyProperties(item, "property", "subject", "attribute", "type", "freshnessSeconds", "currencySymbol", "unit") ||
                !StdioManifestJson.TryGetString(item, "property", out var property) ||
                !StdioManifestJson.TryGetString(item, "subject", out var subject) ||
                !StdioManifestJson.TryGetString(item, "attribute", out var attribute) ||
                !StdioManifestJson.TryGetString(item, "type", out var type) ||
                property!.Length > 128 ||
                subject!.Length > 256 ||
                attribute!.Length > 128 ||
                !properties.Add(property))
            {
                return false;
            }

            string? currencySymbol = null;

            if (item.TryGetProperty("currencySymbol", out _) &&
                (!StdioManifestJson.TryGetString(item, "currencySymbol", out currencySymbol) ||
                 currencySymbol!.Length > 8))
            {
                return false;
            }

            string? unit = null;

            if (item.TryGetProperty("unit", out _) &&
                (!StdioManifestJson.TryGetString(item, "unit", out unit) || unit!.Length > 32))
            {
                return false;
            }

            var valueType = type switch
            {
                "string" => ToolObservationValueType.String,
                "number" => ToolObservationValueType.Number,
                "boolean" => ToolObservationValueType.Boolean,
                _ => (ToolObservationValueType?)null
            };

            var freshnessSeconds = 300;

            if (item.TryGetProperty("freshnessSeconds", out var freshness) &&
                (!freshness.TryGetInt32(out freshnessSeconds) ||
                 freshnessSeconds < 1 ||
                 freshnessSeconds > 604800))
            {
                return false;
            }

            if (valueType is null ||
                (currencySymbol is not null && valueType != ToolObservationValueType.Number) ||
                (unit is not null && valueType != ToolObservationValueType.Number) ||
                (currencySymbol is not null && unit is not null))
            {
                return false;
            }

            parsed.Add(new ToolObservationBinding(
                property,
                subject,
                attribute,
                valueType.Value,
                freshnessSeconds,
                currencySymbol,
                unit));
        }

        bindings = parsed.ToImmutable();
        return true;
    }
}
