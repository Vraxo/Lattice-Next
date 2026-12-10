using System.Collections.Immutable;
using System.Text.Json;
using System.Text.RegularExpressions;
using Lattice.Core.Tools;
using Lattice.Core.Verification;

namespace Lattice.Tooling.Stdio;

/// <summary>
/// Loads one stdio tool manifest: the document gate, the required identity fields, and the command
/// resolution. The observation bindings and the permission set are read by
/// <see cref="StdioManifestObservationBindings"/> and <see cref="StdioManifestPermissions"/>; the
/// argument, input, intent, and verification sections are read by
/// <see cref="StdioManifestArguments"/>, <see cref="StdioManifestIntents"/>, and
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
                !StdioManifestPermissions.TryGetPermissions(root, out var permissions) ||
                !StdioManifestIntents.TryGetIntents(root, inputs, out var intents) ||
                !StdioManifestObservationBindings.TryGetObservationBindings(root, out var observationBindings) ||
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
