using System.Text.Json;
using Lattice.Server;
using Xunit;

namespace Lattice.Server.Tests;

public sealed class OpenAiChatMessageTests
{
    [Fact]
    public void GetText_returns_string_content()
    {
        using var document = JsonDocument.Parse("\"hello\"");
        var message = new OpenAiChatMessage("user", document.RootElement);

        Assert.Equal("hello", message.GetText());
    }

    [Fact]
    public void GetText_joins_text_parts_and_ignores_non_text_parts()
    {
        using var document = JsonDocument.Parse("""
            [
              { "type": "text", "text": "first" },
              { "type": "image_url", "image_url": { "url": "ignored" } },
              { "type": "text", "text": "second" }
            ]
            """);
        var message = new OpenAiChatMessage("user", document.RootElement);

        Assert.Equal($"first{Environment.NewLine}second", message.GetText());
    }

    [Fact]
    public void GetText_returns_empty_for_unsupported_content()
    {
        using var document = JsonDocument.Parse("42");
        var message = new OpenAiChatMessage("user", document.RootElement);

        Assert.Equal(string.Empty, message.GetText());
    }
}
