using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Lattice.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace Lattice.Server.Tests;

public sealed class OpenAiChatCompletionTests
{
    [Fact]
    public async Task Models_endpoint_returns_the_lattice_model()
    {
        await using var app = CreateApp();
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        using var response = await http.GetAsync("/v1/models");
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("list", document.RootElement.GetProperty("object").GetString());
        Assert.Equal(
            "lattice-next",
            document.RootElement.GetProperty("data")[0].GetProperty("id").GetString());
    }

    [Fact]
    public async Task Chat_completions_replay_user_messages_in_one_lattice_session()
    {
        await using var app = CreateApp();
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        using var response = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new[]
                {
                    new { role = "user", content = "Fido is a dog." },
                    new { role = "assistant", content = "Stored fact." },
                    new { role = "user", content = "Is Fido a dog?" }
                }
            });
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var content = document.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message")
            .GetProperty("content")
            .GetString();

        Assert.Equal("Yes.", content);
        Assert.Equal("chat.completion", document.RootElement.GetProperty("object").GetString());
    }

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
        Assert.Contains("Yes.", content);
    }

    [Fact]
    public async Task Chat_completions_reject_tool_calls_until_the_runtime_supports_them()
    {
        await using var app = CreateApp();
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        using var response = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new[] { new { role = "user", content = "Hello." } },
                tools = new[]
                {
                    new
                    {
                        type = "function",
                        function = new { name = "read_file", parameters = new { type = "object" } }
                    }
                }
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static WebApplication CreateApp() =>
        LatticeServer.Build(
            [],
            builder =>
            {
                builder.WebHost.UseTestServer();
                builder.Configuration["LATTICE_SERVER_API_KEY"] = "test-secret";
            });

    private static HttpClient CreateAuthorizedClient(WebApplication app)
    {
        var client = app.GetTestClient();
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "test-secret");
        return client;
    }
}
