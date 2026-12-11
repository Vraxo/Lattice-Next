using Lattice.Core.Tools;

namespace Lattice.Tooling.Stdio;

/// <summary>Discovers client-executed function contracts without creating executable tools.</summary>
public static class ClientToolProvider
{
    private const string ManifestFileName = "tool.json";

    private static bool HasCommand(string manifestPath)
    {
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(manifestPath));
            return document.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object &&
                document.RootElement.TryGetProperty("command", out _);
        }
        catch (System.Text.Json.JsonException)
        {
            return true;
        }
    }

    public static bool TryDiscover(
        string toolsDirectory,
        out IReadOnlyList<ToolDescriptor> descriptors,
        out string? error)
    {
        descriptors = Array.Empty<ToolDescriptor>();
        error = null;
        if (string.IsNullOrWhiteSpace(clientToolsDirectory))
        {
            error = "The tools directory must be specified.";
            return false;
        }

        try
        {
            var rootDirectory = Path.GetFullPath(clientToolsDirectory);
            if (!Directory.Exists(rootDirectory))
            {
                return true;
            }

            var discovered = new List<ToolDescriptor>();
            var identifiers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var toolDirectory in Directory.EnumerateDirectories(rootDirectory).OrderBy(path => path, StringComparer.Ordinal))
            {
                var manifestPath = Path.Combine(toolDirectory, ManifestFileName);
                if (!File.Exists(manifestPath))
                {
                    continue;
                }

                if (!HasCommand(manifestPath))
                {
                    continue;
                }

                if (!ClientToolManifestParser.TryLoadDescriptor(manifestPath, out var descriptor, out error))
                {
                    return false;
                }

                if (!identifiers.Add(descriptor!.Id))
                {
                    error = $"More than one tool uses ID '{descriptor.Id}'.";
                    return false;
                }

                discovered.Add(descriptor);
            }

            descriptors = discovered;
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            error = "The configured tools directory could not be read.";
            return false;
        }
    }
}
