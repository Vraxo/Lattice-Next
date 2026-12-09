using System.Text.Json;
using Lattice.Server;
using Xunit;

namespace Lattice.Server.Tests;

public sealed class OpenAiChatCompletionRequestTests
{
    [Fact]
    public void Deserializes_openai_request_fields()
    {
        const string json = """
            {
              "model": "lattice-next",
              "stream": true,
              "messages": [{ "role": "user", "content": "hello" }],
              "tools": [],
              "tool_choice": "none"
            }
            """;

        var request = JsonSerializer.Deserialize<OpenAiChatCompletionRequest>(json);

        Assert.NotNull(request);
        Assert.Equal("lattice-next", request.Model);
        Assert.True(request.Stream);
        Assert.Single(request.Messages!);
        Assert.Equal("user", request.Messages[0].Role);
        Assert.Equal(JsonValueKind.Array, request.Tools.ValueKind);
        Assert.Equal("none", request.ToolChoice.GetString());
    }
}
