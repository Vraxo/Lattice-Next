using System.Net.Http.Json;
using System.Text.Json;
using Lattice.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Xunit;

using Xunit;

namespace Lattice.Server.Tests;

public sealed class OpenAiChatCompletionHandlerTests : OpenAiChatCompletionTestBase
{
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
        var message = document.RootElement.GetProperty("choices")[0].GetProperty("message");
        var content = message.GetProperty("content").GetString();
        var reasoning = message.GetProperty("reasoning_content").GetString();

        Assert.Equal("Yes.", content);
        Assert.DoesNotContain("Stored fact:", reasoning);
        Assert.Contains("supporting: 1", reasoning);
        Assert.Equal("chat.completion", document.RootElement.GetProperty("object").GetString());
    }

    [Fact]
    public async Task Chat_completions_only_include_the_latest_turn_in_reasoning_when_history_is_replayed()
    {
        await using var app = CreateApp();
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        using var response = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new object[]
                {
                    new { role = "user", content = "Fido is a dog. Is Fido a dog?" },
                    new { role = "assistant", content = "Yes." },
                    new { role = "user", content = "Fido is a dog. Is Fido a dog?" },
                    new { role = "assistant", content = "Yes." },
                    new { role = "user", content = "Fido is a dog. Is Fido a dog?" }
                }
            });
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var message = document.RootElement.GetProperty("choices")[0].GetProperty("message");
        var content = message.GetProperty("content").GetString();
        var reasoning = message.GetProperty("reasoning_content").GetString();

        Assert.Equal("Yes.", content);
        Assert.Equal(
            1,
            reasoning!.Split("Stored fact: dog(fido)", StringSplitOptions.None).Length - 1);
        Assert.Equal(
            1,
            reasoning.Split("Evaluated the question against available evidence", StringSplitOptions.None).Length - 1);
        Assert.Contains("supporting: 1", reasoning);
    }

    [Fact]
    public async Task Chat_completions_acknowledge_a_standalone_stored_fact()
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
                    new { role = "user", content = "Fido is a dog." }
                }
            });
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var message = document.RootElement.GetProperty("choices")[0].GetProperty("message");
        var content = message.GetProperty("content").GetString();

        Assert.Equal("Stored fact: dog(fido)", content);
    }

    [Fact]
    public async Task Chat_completions_keep_stored_fact_acknowledgement_in_reasoning_when_answering_same_message()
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
                    new { role = "user", content = "Fido is a dog. Is Fido a dog?" }
                }
            });
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var message = document.RootElement.GetProperty("choices")[0].GetProperty("message");
        var content = message.GetProperty("content").GetString();
        var reasoning = message.GetProperty("reasoning_content").GetString();

        Assert.Equal("Yes.", content);
        Assert.DoesNotContain("Stored fact:", content);
        Assert.Contains("Stored fact: dog(fido)", reasoning);
        Assert.Contains("supporting: 1", reasoning);
    }
}
