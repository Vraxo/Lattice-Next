using System.Collections.Immutable;
using System.Text.Json;
using System.Text.RegularExpressions;
using Lattice.Core.Tools;
using Lattice.Core.Verification;

namespace Lattice.Tooling.Stdio;

/// <summary>
/// Loads one stdio tool manifest: the document gate, the required identity fields, the command resolution,
/// the observation bindings, and the permission set. The argument, input, intent, and verification sections
/// are read by <see cref="StdioManifestArguments"/>, <see cref="StdioManifestIntents"/>, and
/// <see cref="StdioManifestVerification"/>; the JSON shapes they share come from
/// <see cref="StdioManifestJson"/>.
/// </summary>
internal static class StdioToolManifestParser
{
    private const long MaximumManifestBytes = 1024 * 1024;

    internal static bool TryLoadTool(
        string manifestPath,
        string toolDirectory,
        out ITool? tool,
        out string? error) =>
        TryLoadTool(manifestPath, toolDirectory, out tool, out error, out _);

    internal static bool TryLoadTool(
        string manifestPath,
        string toolDirectory,
        out ITool? tool,
        out string? error,
        out bool clientOnly)
    {
        tool = null;
        error = null;
        clientOnly = false;

        try
        {
            var file = new FileInfo(manifestPath);

            if (file.Length > MaximumManifestBytes)
            {
                error = $"Tool manifest '{manifestPath}' exceeds the one-megabyte limit.";
                return false;
            }

            using var document = JsonDocument.Parse(File.ReadAllText(manifestPath));
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object ||
                !StdioManifestJson.HasOnlyProperties(
                    root,
                    "protocolVersion",
                    "id",
                    "name",
                    "description",
                    "command",
                    "arguments",
                    "inputs",
                    "permissions",
                    "intents",
                    "observationBindings",
                    "verificationCapabilities",
                    "clientOnly"))
            {
                error = $"Tool manifest '{manifestPath}' has an invalid root object or unknown properties.";
                return false;
            }

            if (root.TryGetProperty("clientOnly", out var clientOnlyValue))
            {
                if (clientOnlyValue.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                {
                    error = $"Tool manifest '{manifestPath}' has an invalid clientOnly value.";
                    return false;
                }

                clientOnly = clientOnlyValue.GetBoolean();
            }

            if (!StdioManifestJson.TryGetInteger(root, "protocolVersion", out var protocolVersion) ||
                protocolVersion != 1)
            {
                error = $"Tool manifest '{manifestPath}' uses an unsupported protocol version.";
                return false;
            }

            if (!StdioManifestJson.TryGetString(root, "id", out var id) ||
                !StdioManifestJson.TryGetString(root, "name", out var name) ||
                !StdioManifestJson.TryGetString(root, "description", out var description) ||
                !StdioManifestJson.TryGetString(root, "command", out var command))
            {
                error = $"Tool manifest '{manifestPath}' must define id, name, description, and command.";
                return false;
            }

            if (!StdioManifestArguments.TryGetArguments(root, out var arguments) ||
                !StdioManifestArguments.TryGetInputs(root, out var inputs) ||
                !TryGetPermissions(root, out var permissions) ||
                !StdioManifestIntents.TryGetIntents(root, inputs, out var intents) ||
                !TryGetObservationBindings(root, out var observationBindings) ||
                !StdioManifestVerification.TryGetVerificationCapabilities(root, out var verificationCapabilities))
            {
                error = $"Tool manifest '{manifestPath}' contains an invalid arguments, inputs, permissions, intents, or observation bindings value.";
                return false;
            }

            if (!TryResolveCommand(command!, toolDirectory, out var resolvedCommand))
            {
                error = $"Tool manifest '{manifestPath}' points to an executable outside its tool directory.";
                return false;
            }

            var descriptor = new ToolDescriptor(
                id!,
                name!,
                description!,
                inputs,
                permissions,
                intents,
                observationBindings,
                verificationCapabilities);

            if (string.IsNullOrWhiteSpace(descriptor.Id) ||
                string.IsNullOrWhiteSpace(descriptor.Name) ||
                string.IsNullOrWhiteSpace(descriptor.Description))
            {
                error = $"Tool manifest '{manifestPath}' contains an empty required value.";
                return false;
            }

            tool = new StdioTool(
                descriptor,
                resolvedCommand!,
                arguments,
                Path.GetFullPath(toolDirectory));

            return true;
        }
        catch (Exception exception) when (
            exception is IOException or
            UnauthorizedAccessException or
            JsonException or
            ArgumentException or
            NotSupportedException)
        {
            error = $"Tool manifest '{manifestPath}' could not be read or parsed.";
            return false;
        }
    }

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

    internal static bool TryGetPermissions(
        JsonElement root,
        out ToolPermission permissions)
    {
        permissions = ToolPermission.None;

        if (!root.TryGetProperty("permissions", out var value))
        {
            return true;
        }

        if (value.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                return false;
            }

            permissions |= item.GetString() switch
            {
                "read" => ToolPermission.Read,
                "write" => ToolPermission.Write,
                _ => (ToolPermission)(-1)
            };

            if ((permissions & ~(ToolPermission.Read | ToolPermission.Write)) != 0)
            {
                return false;
            }
        }

        return true;
    }

    internal static bool TryResolveCommand(
        string command,
        string toolDirectory,
        out string? resolvedCommand)
    {
        resolvedCommand = null;

        if (string.IsNullOrWhiteSpace(command))
        {
            return false;
        }

        if (Path.IsPathRooted(command))
        {
            resolvedCommand = command;
            return true;
        }

        if (!command.Contains(Path.DirectorySeparatorChar) &&
            !command.Contains(Path.AltDirectorySeparatorChar))
        {
            var localCommandPath = Path.Combine(toolDirectory, command);

            resolvedCommand = File.Exists(localCommandPath)
                ? Path.GetFullPath(localCommandPath)
                : command;
            return true;
        }

        var fullToolDirectory = Path.GetFullPath(toolDirectory);
        var fullCommandPath = Path.GetFullPath(command, fullToolDirectory);
        var relativePath = Path.GetRelativePath(fullToolDirectory, fullCommandPath);

        if (relativePath == ".." ||
            relativePath.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ||
            Path.IsPathRooted(relativePath))
        {
            return false;
        }

        resolvedCommand = fullCommandPath;
        return true;
    }
}
