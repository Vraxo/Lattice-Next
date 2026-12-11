using System.Text.Json;
using Lattice.Tooling.Stdio;
using Xunit;

namespace Lattice.Server.Tests;

public sealed class ClientToolProviderTests
{
    [Fact]
    public void Discovers_client_contract_without_an_executable()
    {
        using var directory = new TemporaryManifestDirectory(CreateManifest());

        var discovered = ClientToolProvider.TryDiscover(
            directory.Path,
            out var descriptors,
            out var error);

        Assert.True(discovered, error);
        var descriptor = Assert.Single(descriptors);
        Assert.Equal("workspace.read", descriptor.Id);
        Assert.Equal("Read workspace file", descriptor.Name);
        Assert.Empty(Directory.EnumerateFiles(directory.Path, "main.py", SearchOption.AllDirectories));
    }

    [Fact]
    public void Rejects_execution_fields_in_client_contract()
    {
        using var directory = new TemporaryManifestDirectory(
            CreateManifest().Replace(
                "\"description\": \"Reads a workspace file.\"",
                "\"description\": \"Reads a workspace file.\", \"command\": \"python\"",
                StringComparison.Ordinal));

        var discovered = ClientToolProvider.TryDiscover(
            directory.Path,
            out var descriptors,
            out var error);

        Assert.True(discovered, error);
        Assert.Empty(descriptors);
    }

    [Fact]
    public void External_provider_skips_client_contracts()
    {
        using var directory = new TemporaryManifestDirectory(CreateManifest());

        var discovered = StdioToolProvider.TryDiscover(
            directory.Path,
            out var tools,
            out var error);

        Assert.True(discovered, error);
        Assert.Empty(tools);
    }

    private static string CreateManifest() =>
        """
        {
          "protocolVersion": 1,
          "id": "workspace.read",
          "name": "Read workspace file",
          "description": "Reads a workspace file.",
          "inputs": [
            {
              "name": "path",
              "description": "Workspace-relative file path.",
              "type": "string",
              "required": true
            }
          ],
          "permissions": ["read"],
          "intents": []
        }
        """;

    private sealed class TemporaryManifestDirectory : IDisposable
    {
        public TemporaryManifestDirectory(string manifest)
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"lattice-client-tool-{Guid.NewGuid():N}");
            var toolDirectory = Directory.CreateDirectory(
                System.IO.Path.Combine(Path, "read-file"));
            File.WriteAllText(
                System.IO.Path.Combine(toolDirectory.FullName, "tool.json"),
                manifest);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
    }
}
