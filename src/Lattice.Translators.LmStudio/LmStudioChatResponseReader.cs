using System.Text.Json;

namespace Lattice.Translators.LmStudio;

/// <summary>Reads the assistant message out of an LM Studio native chat completion response.</summary>
internal static class LmStudioChatResponseReader
{
    internal static string GetAssistantMessageContent(JsonElement response)
    {
        if (!response.TryGetProperty("output", out var output) ||
            output.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("LM Studio returned a native chat response without an output array.");
        }

        var messages = new List<string>();
        var outputTypes = new List<string>();

        foreach (var item in output.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object ||
                !item.TryGetProperty("type", out var typeElement) ||
                typeElement.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            var type = typeElement.GetString();
            if (type is not null)
            {
                outputTypes.Add(type);
            }

            if (!string.Equals(type, "message", StringComparison.Ordinal))
            {
                continue;
            }

            if (!item.TryGetProperty("content", out var contentElement) ||
                contentElement.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            var content = contentElement.GetString();
            if (!string.IsNullOrWhiteSpace(content))
            {
                messages.Add(content);
            }
        }

        var messageContent = string.Concat(messages);
        if (!string.IsNullOrWhiteSpace(messageContent))
        {
            return messageContent;
        }

        var outputDescription = outputTypes.Count == 0
            ? "none"
            : string.Join(", ", outputTypes.Distinct(StringComparer.Ordinal));
        var reasoningDescription = GetReasoningTokenCount(response) is { } reasoningTokens &&
            reasoningTokens > 0
                ? $" The model produced {reasoningTokens} reasoning token(s), but no message content."
                : string.Empty;

        throw new JsonException(
            $"LM Studio returned no assistant message. Output item types: {outputDescription}.{reasoningDescription}");
    }

    internal static int? GetReasoningTokenCount(JsonElement response) =>
        response.TryGetProperty("stats", out var stats) &&
        stats.ValueKind == JsonValueKind.Object &&
        stats.TryGetProperty("reasoning_output_tokens", out var reasoningTokens) &&
        reasoningTokens.TryGetInt32(out var count)
            ? count
            : null;
}
