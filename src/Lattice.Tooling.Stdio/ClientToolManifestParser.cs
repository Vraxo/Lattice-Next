using System.Text.Json;
using Lattice.Core.Tools;

namespace Lattice.Tooling.Stdio;

internal static class ClientToolManifestParser
{
    private const long MaximumManifestBytes = 1024 * 1024;

    internal static bool TryLoadDescriptor(
        string manifestPath,
        out ToolDescriptor? descriptor,
        out string? error,
        bool allowExternalExecutionFields = false)
    {
        descriptor = null;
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
            var allowedProperties = allowExternalExecutionFields
                ? new[] { "protocolVersion", "id", "name", "description", "command", "arguments", "inputs", "permissions", "intents", "observationBindings", "verificationCapabilities" }
                : new[] { "protocolVersion", "id", "name", "description", "inputs", "permissions", "intents", "observationBindings", "verificationCapabilities" };

            if (root.ValueKind != JsonValueKind.Object ||
                !StdioManifestJson.HasOnlyProperties(root, allowedProperties))
            {
                error = $"Tool manifest '{manifestPath}' has an invalid root object or execution fields.";
                return false;
            }

            if (!StdioManifestJson.TryGetInteger(root, "protocolVersion", out var protocolVersion) ||
                protocolVersion != 1 ||
                !StdioManifestJson.TryGetString(root, "id", out var id) ||
                !StdioManifestJson.TryGetString(root, "name", out var name) ||
                !StdioManifestJson.TryGetString(root, "description", out var description) ||
                !StdioManifestArguments.TryGetInputs(root, out var inputs) ||
                !StdioManifestPermissions.TryGetPermissions(root, out var permissions) ||
                !StdioManifestIntents.TryGetIntents(root, inputs, out var intents) ||
                !StdioManifestObservationBindings.TryGetObservationBindings(root, out var observationBindings) ||
                !StdioManifestVerification.TryGetVerificationCapabilities(root, out var verificationCapabilities))
            {
                error = $"Tool manifest '{manifestPath}' contains invalid descriptor metadata.";
                return false;
            }

            descriptor = new ToolDescriptor(
                id!,
                name!,
                description!,
                inputs,
                permissions,
                intents,
                observationBindings,
                verificationCapabilities);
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
}
