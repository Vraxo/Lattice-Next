using System.Collections.Immutable;
using System.Text.Json;
using Lattice.Core.Tools;
using static Lattice.Tooling.Stdio.StdioManifestJson;

namespace Lattice.Tooling.Stdio;

/// <summary>Reads the argument list and input descriptors a tool manifest declares, including the input type and requiredness of each declared input.</summary>
internal static class StdioManifestArguments
{
    internal static bool TryGetArguments(
        JsonElement root,
        out IReadOnlyList<string> arguments)
    {
        arguments = Array.Empty<string>();

        if (!root.TryGetProperty("arguments", out var value))
        {
            return true;
        }

        if (value.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var parsed = new List<string>();

        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                return false;
            }

            parsed.Add(item.GetString()!);
        }

        arguments = parsed;
        return true;
    }

    internal static bool TryGetInputs(
        JsonElement root,
        out ImmutableArray<ToolInputDescriptor> inputs)
    {
        inputs = ImmutableArray<ToolInputDescriptor>.Empty;

        if (!root.TryGetProperty("inputs", out var value))
        {
            return true;
        }

        if (value.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var parsed = ImmutableArray.CreateBuilder<ToolInputDescriptor>();
        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object ||
                !HasOnlyProperties(item, "name", "description", "type", "required") ||
                !TryGetString(item, "name", out var name) ||
                !TryGetString(item, "description", out var description) ||
                !TryGetString(item, "type", out var type) ||
                string.IsNullOrWhiteSpace(name) ||
                string.IsNullOrWhiteSpace(description) ||
                !names.Add(name!))
            {
                return false;
            }

            var inputType = type switch
            {
                "string" => ToolInputType.String,
                "number" => ToolInputType.Number,
                "boolean" => ToolInputType.Boolean,
                _ => (ToolInputType?)null
            };

            if (inputType is null)
            {
                return false;
            }

            var required = true;

            if (item.TryGetProperty("required", out var requiredValue))
            {
                if (requiredValue.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                {
                    return false;
                }

                required = requiredValue.GetBoolean();
            }

            parsed.Add(new ToolInputDescriptor(
                name!,
                description!,
                inputType.Value,
                required));
        }

        inputs = parsed.ToImmutable();
        return true;
    }
}
