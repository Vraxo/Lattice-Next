using System.Text.Json;

namespace Lattice.Tooling.Stdio;

/// <summary>Reads the scalar and object shapes every tool manifest field is validated through.</summary>
internal static class StdioManifestJson
{
    internal static bool TryGetString(
        JsonElement element,
        string propertyName,
        out string? value)
    {
        value = null;

        if (!element.TryGetProperty(propertyName, out var property) ||
            property.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        value = property.GetString();
        return !string.IsNullOrWhiteSpace(value);
    }

    internal static bool TryGetInteger(
        JsonElement element,
        string propertyName,
        out int value)
    {
        value = 0;

        return element.TryGetProperty(propertyName, out var property) &&
            property.ValueKind == JsonValueKind.Number &&
            property.TryGetInt32(out value);
    }

    internal static bool HasOnlyProperties(
        JsonElement element,
        params string[] allowedProperties)
    {
        var allowed = new HashSet<string>(allowedProperties, StringComparer.Ordinal);
        var supplied = new HashSet<string>(StringComparer.Ordinal);

        foreach (var property in element.EnumerateObject())
        {
            if (!allowed.Contains(property.Name) || !supplied.Add(property.Name))
            {
                return false;
            }
        }

        return true;
    }
}
