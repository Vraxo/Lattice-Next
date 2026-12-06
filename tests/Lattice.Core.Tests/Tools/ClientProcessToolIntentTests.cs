using System.Text.Json;
using Lattice.Core.Intelligence;
using Xunit;

namespace Lattice.Core.Tests.Tools;

public sealed class ClientProcessToolIntentTests
{
    [Theory]
    [InlineData("Run command printf Lattice_process_bridge_ok.", "printf Lattice_process_bridge_ok", 120)]
    [InlineData("Execute command git status --short.", "git status --short", 120)]
    [InlineData("Run command dotnet build.", "dotnet build", 120)]
    [InlineData("Run command with timeout 240 seconds dotnet test.", "dotnet test", 240)]
    public void Resolves_host_neutral_process_commands_from_the_client_manifest(
        string input,
        string expectedCommand,
        int expectedTimeoutSeconds)
    {
        var descriptor = Assert.Single(
            BundledToolTestSupport.DiscoverAllTools(),
            tool => tool.Descriptor.Id == "lattice_process").Descriptor;

        var recognizers = descriptor.Intents.Select(
            definition => new ManifestToolIntentRecognizer(descriptor, definition));
        var resolution = new ToolIntentResolver(recognizers).Resolve(input);

        Assert.True(resolution.IsResolved, $"No unambiguous process intent matched: {input}");
        Assert.Equal("lattice_process", resolution.Intent!.ToolId);

        using var arguments = JsonDocument.Parse(resolution.Intent.ArgumentsJson);
        Assert.Equal(expectedCommand, arguments.RootElement.GetProperty("command").GetString());
        Assert.Equal(expectedTimeoutSeconds, arguments.RootElement.GetProperty("timeoutSeconds").GetInt32());
        Assert.False(arguments.RootElement.TryGetProperty("shell", out _));
    }
}
