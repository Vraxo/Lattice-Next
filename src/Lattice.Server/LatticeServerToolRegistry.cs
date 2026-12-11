using Lattice.Core.Intelligence;
using Lattice.Core.Tools;
using Lattice.Tooling.Stdio;

namespace Lattice.Server;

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

        var clientToolsDirectory = configuration["LATTICE_CLIENT_TOOLS_DIR"];
        if (string.IsNullOrWhiteSpace(clientToolsDirectory))
        {
            clientToolsDirectory = Path.Combine(Environment.CurrentDirectory, "client-tools");
        }

        if (!StdioToolProvider.TryDiscover(toolsDirectory, out var externalTools, out var externalError))
        {
            throw new InvalidOperationException(externalError ?? "The configured external tools could not be discovered.");
        }

        if (!ClientToolProvider.TryDiscover(clientToolsDirectory, out var clientDescriptors, out var clientError))
        {
            throw new InvalidOperationException(clientError ?? "The configured client tools could not be discovered.");
        }

        var toolDescriptors = externalTools.Select(tool => tool.Descriptor).Concat(clientDescriptors).ToArray();
        descriptors = toolDescriptors.ToDictionary(descriptor => descriptor.Id, StringComparer.OrdinalIgnoreCase);
        var recognizers = toolDescriptors
            .Where(descriptor => !descriptor.Intents.IsDefaultOrEmpty)
            .SelectMany(descriptor => descriptor.Intents.Select(definition => new ManifestToolIntentRecognizer(descriptor, definition)));
        intentResolver = new ToolIntentResolver(recognizers);
    }

    public ToolIntentResolution Resolve(string input, ToolObservation? latestObservation = null) =>
        intentResolver.Resolve(input, latestObservation);

    public ToolDescriptor? GetDescriptor(string toolId) =>
        descriptors.TryGetValue(toolId, out var descriptor) ? descriptor : null;

    public ToolDescriptor? GetDescriptorByFunctionName(string functionName) =>
        descriptors.Values.FirstOrDefault(descriptor =>
            string.Equals(descriptor.Id, functionName, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(descriptor.Name, functionName, StringComparison.OrdinalIgnoreCase));
}
