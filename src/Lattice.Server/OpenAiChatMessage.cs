using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lattice.Server;

internal sealed record OpenAiChatMessage(
    [property: JsonPropertyName("role")] string Role,
    [property: JsonPropertyName("content")] JsonElement Content,
    [property: JsonPropertyName("tool_call_id")] string? ToolCallId = null,
    [property: JsonPropertyName("name")] string? Name = null,
    [property: JsonPropertyName("tool_calls")] JsonElement ToolCalls = default)
{
    public string GetText()
    {
        if (Content.ValueKind == JsonValueKind.String)
        {
            return Content.GetString() ?? string.Empty;
        }

        if (Content.ValueKind != JsonValueKind.Array)
        {
            return string.Empty;
        }

        return string.Join(
            Environment.NewLine,
            Content.EnumerateArray()
                .Where(part =>
                    part.ValueKind == JsonValueKind.Object &&
                    part.TryGetProperty("type", out var type) &&
                    type.GetString() == "text" &&
                    part.TryGetProperty("text", out _))
                .Select(part => part.GetProperty("text").GetString())
                .Where(text => !string.IsNullOrWhiteSpace(text)));
    }
}
