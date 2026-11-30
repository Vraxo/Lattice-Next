using Lattice.Core.Intelligence;
using Lattice.Core.Tools;
using Lattice.Tooling.Stdio;

namespace Lattice.Server;

/// <summary>
/// Provides the manifest-declared tool capabilities available to HTTP clients.
/// </summary>
internal sealed class LatticeServerToolRegistry
{
    private readonly IReadOnlyDictionary<string, ToolDescriptor> descriptors;
    private readonly ToolIntentResolver intentResolver;

    public LatticeServerToolRegistry(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var toolsDirectory = configuration["LATTICE_TOOLS_DIR"];

        if (string.IsNullOrWhiteSpace(toolsDirectory))
        {
            toolsDirectory = Path.Combine(Environment.CurrentDirectory, "tools");
        }

        if (!StdioToolProvider.TryDiscover(
            toolsDirectory,
            out var tools,
            out var error))
        {
            throw new InvalidOperationException(
                error ?? "The configured external tools could not be discovered.");
        }

        var toolDescriptors = tools
            .Select(tool => tool.Descriptor)
            .ToArray();

        descriptors = toolDescriptors.ToDictionary(
            descriptor => descriptor.Id,
            StringComparer.OrdinalIgnoreCase);

        var recognizers = toolDescriptors
            .Where(descriptor => !descriptor.Intents.IsDefaultOrEmpty)
            .SelectMany(descriptor => descriptor.Intents.Select(
                definition => new ManifestToolIntentRecognizer(descriptor, definition)));

        intentResolver = new ToolIntentResolver(recognizers);
    }

    public ToolIntentResolution Resolve(string input) =>
        intentResolver.Resolve(input);

    public ToolDescriptor? GetDescriptor(string toolId) =>
        descriptors.TryGetValue(toolId, out var descriptor)
            ? descriptor
            : null;
}
