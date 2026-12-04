using System.Text.Json;
using Lattice.Core.Intelligence;
using Xunit;

namespace Lattice.Core.Tests.Tools;

public sealed class PiShellToolIntentTests
{
    [Theory]
    [InlineData("Run bash command printf Lattice_shell_bridge_ok.", "printf Lattice_shell_bridge_ok", "bash"), 120)]
    [InlineData("Run command dotnet build.", "dotnet build", "bash"), 120)]
    [InlineData("Execute bash command git status --short.", "git status --short", "bash"), 120)]
    [InlineData("Run PowerShell command Get-ChildItem.", "Get-ChildItem", "powershell", 120)]
    [InlineData("Run shell command with timeout 240 seconds dotnet test.", "dotnet test", "bash", 240)]
    public void Resolves_shell_commands_from_the_client_only_manifest(
        string input,
        string expectedCommand,
        string expectedShell,
        int expectedTimeoutSeconds)
    {
        var descriptor = Assert.Single(
            BundledToolTestSupport.DiscoverAllTools(),
            tool => tool.Descriptor.Id == "lattice_pi_shell").Descriptor;

        var recognizers = descriptor.Intents.Select(
            definition => new ManifestToolIntentRecognizer(descriptor, definition));
        var resolution = new ToolIntentResolver(recognizers).Resolve(input);

        Assert.True(resolution.IsResolved, $"No unambiguous shell intent matched: {input}");
        Assert.Equal("lattice_pi_shell", resolution.Intent!.ToolId);

        using var arguments = JsonDocument.Parse(resolution.Intent.ArgumentsJson);
        Assert.Equal(expectedShell, arguments.RootElement.GetProperty("shell").GetString());
        Assert.Equal(expectedCommand, arguments.RootElement.GetProperty("command").GetString());
        Assert.Equal(expectedTimeoutSeconds, arguments.RootElement.GetProperty("timeoutSeconds").GetInt32());
    }
}
