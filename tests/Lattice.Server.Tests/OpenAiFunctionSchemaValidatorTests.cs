using System.Net.Http.Json;
using System.Text.Json;
using Lattice.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Xunit;

using Xunit;

namespace Lattice.Server.Tests;

public sealed class OpenAiFunctionSchemaValidatorTests : OpenAiChatCompletionTestBase
{
    [Fact]
    public async Task Chat_completions_reject_a_tool_schema_with_a_mismatched_argument_type()
    {
        using var toolDirectory = new TemporaryToolDirectory();
        await using var app = CreateApp(toolDirectory.Path);
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        using var response = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new[] { new { role = "user", content = "Echo hello from Lattice." } },
                tools = new[]
                {
                    new
                    {
                        type = "function",
                        function = new
                        {
                            name = "echo",
                            parameters = new
                            {
                                type = "object",
                                properties = new { message = new { type = "number" } },
                                required = new[] { "message" }
                            }
                        }
                    }
                }
            });
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadAsStringAsync();
        Assert.Contains("parameter schema is incompatible", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Chat_completions_reject_a_schema_that_requires_unknown_arguments()
    {
        using var toolDirectory = new TemporaryToolDirectory();
        await using var app = CreateApp(toolDirectory.Path);
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        using var response = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new[] { new { role = "user", content = "Echo hello from Lattice." } },
                tools = new[]
                {
                    new
                    {
                        type = "function",
                        function = new
                        {
                            name = "echo",
                            parameters = new
                            {
                                type = "object",
                                properties = new
                                {
                                    message = new { type = "string" },
                                    required_extra = new { type = "string" }
                                },
                                required = new[] { "message", "required_extra" }
                            }
                        }
                    }
                }
            });
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadAsStringAsync();
        Assert.Contains("parameter schema is incompatible", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Accepts_arguments_matching_advertised_manifest_inputs()
    {
        var descriptor = new Lattice.Core.Tools.ToolDescriptor(
            "echo",
            "Echo",
            "Returns the supplied message.",
            [new Lattice.Core.Tools.ToolInputDescriptor(
                "message",
                "The message to echo.",
                Lattice.Core.Tools.ToolInputType.String)]);
        using var tools = JsonDocument.Parse("""
            [{
              "type": "function",
              "function": {
                "name": "echo",
                "parameters": {
                  "type": "object",
                  "properties": { "message": { "type": "string" } },
                  "required": ["message"],
                  "additionalProperties": false
                }
              }
            }]
            """);

        var valid = OpenAiFunctionSchemaValidator.TryGetAdvertisedFunctionName(
            tools.RootElement,
            descriptor,
            """{"message":"hello"}""",
            out var functionName);

        Assert.True(valid);
        Assert.Equal("echo", functionName);
    }

    [Fact]
    public void Rejects_arguments_with_an_unadvertised_property()
    {
        var descriptor = new Lattice.Core.Tools.ToolDescriptor(
            "echo",
            "Echo",
            "Returns the supplied message.",
            [new Lattice.Core.Tools.ToolInputDescriptor(
                "message",
                "The message to echo.",
                Lattice.Core.Tools.ToolInputType.String)]);
        using var tools = JsonDocument.Parse("""
            [{
              "type": "function",
              "function": {
                "name": "echo",
                "parameters": {
                  "type": "object",
                  "properties": { "message": { "type": "string" } },
                  "required": ["message"]
                }
              }
            }]
            """);

        var valid = OpenAiFunctionSchemaValidator.TryGetAdvertisedFunctionName(
            tools.RootElement,
            descriptor,
            """{"message":"hello","extra":true}""",
            out _);

        Assert.False(valid);
    }

}
