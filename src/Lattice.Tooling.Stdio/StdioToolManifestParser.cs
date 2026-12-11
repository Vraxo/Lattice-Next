using System.Text.Json;
using Lattice.Core.Tools;

namespace Lattice.Tooling.Stdio;

internal static class StdioToolManifestParser
{
    private const long MaximumManifestBytes = 1024 * 1024;

    internal static bool TryLoadTool(
        string manifestPath,
        string toolDirectory,
        out ITool? tool,
        out string? error)
    {
        tool = null;
        error = null;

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
                    "verificationCapabilities"))
            {
                error = $"Tool manifest '{manifestPath}' has an invalid root object or unknown properties.";
                return false;
            }

            if (!StdioManifestJson.TryGetInteger(root, "protocolVersion", out var protocolVersion) ||
                protocolVersion != 1)
            {
                error = $"Tool manifest '{manifestPath}' uses an unsupported protocol version.";
                return false;
            }

            if (!StdioManifestJson.TryGetString(root, "command", out var command) ||
                !StdioManifestArguments.TryGetArguments(root, out var arguments) ||
                !ClientToolManifestParser.TryLoadDescriptor(
                    manifestPath,
                    out var descriptor,
                    out error,
                    allowExternalExecutionFields: true))
            {
                error ??= $"Tool manifest '{manifestPath}' must define a valid command and arguments.";
                return false;
            }

            if (!TryResolveCommand(command!, toolDirectory, out var resolvedCommand))
            {
                error = $"Tool manifest '{manifestPath}' points to an executable outside its tool directory.";
                return false;
            }

            tool = new StdioTool(
                descriptor!,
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
