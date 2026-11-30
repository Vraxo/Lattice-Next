using System.Text.Json;
using System.Text.Json.Serialization;
using Lattice.Client;

namespace Lattice.Server;

/// <summary>
/// Exposes the supported OpenAI Chat Completions API surface over the Lattice runtime.
/// </summary>
internal static class OpenAiChatCompletionApi
{
    private const string DefaultModel = "lattice-next";

    public static void MapEndpoints(WebApplication app)
    {
        app.MapGet("/v1/models", () => Results.Ok(new
        {
            @object = "list",
            data = new[]
            {
                new
                {
                    id = DefaultModel,
                    @object = "model",
                    created = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                    owned_by = "vraxo"
                }
            }
        }));

        app.MapPost("/v1/chat/completions", CompleteAsync);
    }

    private static async Task<IResult> CompleteAsync(
        OpenAiChatCompletionRequest request,
        LatticeSessionRegistry sessions,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (request.Messages is null || request.Messages.Count == 0)
        {
            return OpenAiError.BadRequest("The messages field must contain at least one message.");
        }

        if (request.Tools.ValueKind == JsonValueKind.Array && request.Tools.GetArrayLength() > 0)
        {
            return OpenAiError.BadRequest(
                "Tool calling is not supported by the current Lattice runtime.");
        }

        var userMessages = request.Messages
            .Where(message => string.Equals(message.Role, "user", StringComparison.OrdinalIgnoreCase))
            .Select(message => message.GetText())
            .Where(message => !string.IsNullOrWhiteSpace(message))
            .ToArray();

        if (userMessages.Length == 0)
        {
            return OpenAiError.BadRequest("At least one non-empty user message is required.");
        }

        await using var session = await sessions.CreateAsync(cancellationToken);
        LatticeTurnResult? lastTurn = null;

        foreach (var message in userMessages)
        {
            lastTurn = await session.SubmitAsync(message, cancellationToken);

            if (!lastTurn.IsSuccess)
            {
                break;
            }
        }

        var content = FormatResponse(lastTurn);
        var completionId = $"chatcmpl-{Guid.NewGuid():N}";
        var created = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var model = string.IsNullOrWhiteSpace(request.Model) ? DefaultModel : request.Model;

        if (request.Stream)
        {
            await WriteStreamAsync(
                context,
                completionId,
                created,
                model,
                content,
                cancellationToken);
            return Results.Empty;
        }

        return Results.Ok(new
        {
            id = completionId,
            @object = "chat.completion",
            created,
            model,
            choices = new[]
            {
                new
                {
                    index = 0,
                    message = new
                    {
                        role = "assistant",
                        content
                    },
                    finish_reason = "stop"
                }
            }
        });
    }

    private static string FormatResponse(LatticeTurnResult? turn)
    {
        if (turn is null)
        {
            return "I couldn't process an empty conversation.";
        }

        if (!turn.IsSuccess)
        {
            return turn.Error ?? "The input could not be processed.";
        }

        var messages = turn.Utterances.Select(FormatUtterance)
            .Where(message => !string.IsNullOrWhiteSpace(message));

        return string.Join(Environment.NewLine, messages);
    }

    private static string FormatUtterance(LatticeUtteranceResult utterance)
    {
        return utterance.Kind switch
        {
            LatticeUtteranceResultKind.StatementStored =>
                $"Stored {(utterance.EntryKind ?? LatticeKnowledgeEntryKind.Fact).ToString().ToLowerInvariant()}: {utterance.Meaning}",
            LatticeUtteranceResultKind.QuestionAnswered => FormatAnswer(utterance),
            LatticeUtteranceResultKind.TaskCompleted =>
                utterance.Message ?? string.Empty,
            LatticeUtteranceResultKind.ObjectiveReceived or
            LatticeUtteranceResultKind.ObjectiveInformationReceived =>
                utterance.Message ?? "Objective updated.",
            LatticeUtteranceResultKind.ClarificationRequired =>
                utterance.Message ?? "Please clarify.",
            LatticeUtteranceResultKind.InformationUnavailable or
            LatticeUtteranceResultKind.StatementRejected or
            LatticeUtteranceResultKind.UnsupportedQuestion =>
                utterance.Message ?? "The request could not be processed.",
            _ => utterance.Message ?? utterance.Meaning ?? string.Empty
        };
    }

    private static string FormatAnswer(LatticeUtteranceResult utterance)
    {
        return utterance.TruthValue switch
        {
            LatticeTruthValue.True => "Yes.",
            LatticeTruthValue.False => "No.",
            LatticeTruthValue.Both =>
                "There is contradictory evidence: both the statement and its negation are supported.",
            _ => "Unknown."
        };
    }

    private static async Task WriteStreamAsync(
        HttpContext context,
        string completionId,
        long created,
        string model,
        string content,
        CancellationToken cancellationToken)
    {
        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = "text/event-stream";
        context.Response.Headers["Cache-Control"] = "no-cache";
        context.Response.Headers["Connection"] = "keep-alive";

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
                        delta = new { },
                        finish_reason = "stop"
                    }
                }
            },
            cancellationToken);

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
    [property: JsonPropertyName("tools")] JsonElement Tools = default);

internal sealed record OpenAiChatMessage(
    [property: JsonPropertyName("role")] string Role,
    [property: JsonPropertyName("content")] JsonElement Content)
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

internal static class OpenAiError
{
    public static IResult BadRequest(string message) =>
        Results.BadRequest(new
        {
            error = new
            {
                message,
                type = "invalid_request_error",
                param = (string?)null,
                code = (string?)null
            }
        });
}
