using System.Net.Http.Json;
using System.Text.Json;
using Lattice.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Xunit;

using Xunit;

namespace Lattice.Server.Tests;

public sealed class OpenAiCompletionStreamWriterTests : OpenAiChatCompletionTestBase
{
    [Fact]
    public async Task Chat_completions_support_server_sent_event_streaming()
    {
        await using var app = CreateApp();
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        using var response = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                stream = true,
                messages = new[]
                {
                    new { role = "user", content = "Fido is a dog." },
                    new { role = "user", content = "Is Fido a dog?" }
                }
            });
        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync();

        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("data: [DONE]", content);
        Assert.Contains("\"reasoning_content\":", content);
        Assert.DoesNotContain("Stored fact: dog(fido)", content);
        Assert.Contains("supporting: 1", content);
        Assert.Contains("Yes.", content);
    }

    [Fact]
    public async Task Chat_completions_stream_multiple_tool_calls_with_stable_indices()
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
                stream = true,
                messages = new[] { new { role = "user", content = "Echo first; Echo second" } },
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
                                properties = new { message = new { type = "string" } },
                                required = new[] { "message" }
                            }
                        }
                    }
                }
            });
        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync();

        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("\"index\":0", content);
        Assert.Contains("\"index\":1", content);
        Assert.Contains("\"finish_reason\":\"tool_calls\"", content);
        Assert.Contains("data: [DONE]", content);
    }

    [Fact]
    public async Task Chat_completions_stream_tool_calls_using_openai_chunk_fields()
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
                stream = true,
                messages = new[] { new { role = "user", content = "Echo streaming works." } },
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
                                properties = new { message = new { type = "string" } },
                                required = new[] { "message" }
                            }
                        }
                    }
                }
            });
        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync();

        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("\"tool_calls\"", content);
        Assert.Contains("\"finish_reason\":\"tool_calls\"", content);
        Assert.Contains("data: [DONE]", content);
    }
}
