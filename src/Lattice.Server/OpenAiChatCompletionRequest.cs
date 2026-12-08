using System.Text.Json;
using System.Text.Json.Serialization;
using Lattice.Client;

namespace Lattice.Server;

internal sealed record OpenAiChatCompletionRequest(
    [property: JsonPropertyName("model")] string? Model,
    [property: JsonPropertyName("messages")] List<OpenAiChatMessage>? Messages,
    [property: JsonPropertyName("stream")] bool Stream = false,
    [property: JsonPropertyName("tools")] JsonElement Tools = default,
    [property: JsonPropertyName("tool_choice")] JsonElement ToolChoice = default,
    [property: JsonPropertyName("lattice")] LatticeAcceptanceCriteriaRequest? Lattice = null);
