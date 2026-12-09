using System.Net.Http.Json;
using System.Text.Json;
using Lattice.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Xunit;

using Xunit;

namespace Lattice.Server.Tests;

public sealed class OpenAiConversationContextBuilderTests : OpenAiChatCompletionTestBase
{
    [Fact]
    public async Task Chat_completions_reject_a_tool_result_without_a_matching_call_id()
    {
        using var toolDirectory = new TemporaryCalculatorToolDirectory();
        await using var app = CreateApp(toolDirectory.Path);
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        using var response = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new object[]
                {
                    new { role = "user", content = "Multiply that by 5." },
                    new { role = "tool", tool_call_id = "unknown_call", content = "36" }
                }
            });

        Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
    }
}
