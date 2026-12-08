using System.Collections.Immutable;
using System.Text.Json;
using Lattice.Client;
using Lattice.Core.Context;
using Lattice.Core.Intelligence;
using Lattice.Core.Tools;
using Lattice.Core.Verification;
using Lattice.Runtime;

namespace Lattice.Server;

internal static class OpenAiCompletionStreamWriter
{
    internal static async Task WriteStreamAsync(
        HttpContext context,
        string completionId,
        long created,
        string model,
        string reasoning,
        string content,
        LatticeAcceptanceCriteriaEvaluation? acceptanceCriteriaEvaluation,
        CancellationToken cancellationToken)
    {
        PrepareStream(context);

        await WriteChunkAsync(
            context,
            new
            {
                id = completionId,
                @object = "chat.completion.chunk",
                created,
                model,
                choices = new[]
                {
                    new
                    {
                        index = 0,
                        delta = new { role = "assistant" },
                        finish_reason = (string?)null
                    }
                }
            },
            cancellationToken);

        await WriteChunkAsync(
            context,
            new
            {
                id = completionId,
                @object = "chat.completion.chunk",
                created,
                model,
                choices = new[]
                {
                    new
                    {
                        index = 0,
                        delta = new { reasoning_content = reasoning },
                        finish_reason = (string?)null
                    }
                }
            },
            cancellationToken);

        await WriteChunkAsync(
            context,
            new
            {
                id = completionId,
                @object = "chat.completion.chunk",
                created,
                model,
                choices = new[]
                {
                    new
                    {
                        index = 0,
                        delta = new { content },
                        finish_reason = (string?)null
                    }
                }
            },
            cancellationToken);

        await WriteChunkAsync(
            context,
            new
            {
                id = completionId,
                @object = "chat.completion.chunk",
                created,
                model,
                choices = new[]
                {
                    new
                    {
                        index = 0,
                        delta = new { acceptance_criteria = acceptanceCriteriaEvaluation },
                        finish_reason = "stop"
                    }
                }
            },
            cancellationToken);

        await CompleteStreamAsync(context, cancellationToken);
    }

    internal static async Task WriteToolCallStreamAsync(
        HttpContext context,
        string completionId,
        long created,
        string model,
        IReadOnlyList<OpenAiFunctionToolCall> toolCalls,
        string reasoning,
        CancellationToken cancellationToken)
    {
        PrepareStream(context);

        await WriteChunkAsync(
            context,
            new
            {
                id = completionId,
                @object = "chat.completion.chunk",
                created,
                model,
                choices = new[]
                {
                    new
                    {
                        index = 0,
                        delta = new { role = "assistant" },
                        finish_reason = (string?)null
                    }
                }
            },
            cancellationToken);

        await WriteChunkAsync(
            context,
            new
            {
                id = completionId,
                @object = "chat.completion.chunk",
                created,
                model,
                choices = new[]
                {
                    new
                    {
                        index = 0,
                        delta = new { reasoning_content = reasoning },
                        finish_reason = (string?)null
                    }
                }
            },
            cancellationToken);

        await WriteChunkAsync(
            context,
            new
            {
                id = completionId,
                @object = "chat.completion.chunk",
                created,
                model,
                choices = new[]
                {
                    new
                    {
                        index = 0,
                        delta = new
                        {
                            tool_calls = toolCalls.Select((toolCall, index) => new
                            {
                                index,
                                id = toolCall.Id,
                                type = toolCall.Type,
                                function = new
                                {
                                    name = toolCall.Function.Name,
                                    arguments = toolCall.Function.Arguments
                                }
                            }).ToArray()
                        },
                        finish_reason = (string?)null
                    }
                }
            },
            cancellationToken);

        await WriteChunkAsync(
            context,
            new
            {
                id = completionId,
                @object = "chat.completion.chunk",
                created,
                model,
                choices = new[]
                {
                    new
                    {
                        index = 0,
                        delta = new { },
                        finish_reason = "tool_calls"
                    }
                }
            },
            cancellationToken);

        await CompleteStreamAsync(context, cancellationToken);
    }

    private static void PrepareStream(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = "text/event-stream";
        context.Response.Headers["Cache-Control"] = "no-cache";
        context.Response.Headers["Connection"] = "keep-alive";
    }

    private static async Task CompleteStreamAsync(
        HttpContext context,
        CancellationToken cancellationToken)
    {
        await context.Response.WriteAsync("data: [DONE]\n\n", cancellationToken);
        await context.Response.Body.FlushAsync(cancellationToken);
    }

    private static async Task WriteChunkAsync<T>(
        HttpContext context,
        T chunk,
        CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(chunk);
        await context.Response.WriteAsync($"data: {json}\n\n", cancellationToken);
        await context.Response.Body.FlushAsync(cancellationToken);
    }
}

internal sealed record OpenAiChatCompletionRequest(
    [property: JsonPropertyName("model")] string? Model,
    [property: JsonPropertyName("messages")] List<OpenAiChatMessage>? Messages,
    [property: JsonPropertyName("stream")] bool Stream = false,
    [property: JsonPropertyName("tools")] JsonElement Tools = default,
    [property: JsonPropertyName("tool_choice")] JsonElement ToolChoice = default,
    [property: JsonPropertyName("lattice")] LatticeAcceptanceCriteriaRequest? Lattice = null);

internal sealed record OpenAiChatMessage(
    [property: JsonPropertyName("role")] string Role,
    [property: JsonPropertyName("content")] JsonElement Content,
    [property: JsonPropertyName("tool_call_id")] string? ToolCallId = null,
    [property: JsonPropertyName("name")] string? Name = null,
    [property: JsonPropertyName("tool_calls")] JsonElement ToolCalls = default)
{
}
