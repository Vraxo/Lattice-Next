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
}
