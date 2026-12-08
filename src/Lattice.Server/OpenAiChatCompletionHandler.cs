using Lattice.Client;
using Lattice.Core.Context;
using Lattice.Runtime;

namespace Lattice.Server;

internal static class OpenAiChatCompletionHandler
{
    internal static async Task<IResult> CompleteAsync(
        OpenAiChatCompletionRequest request,
        LatticeSessionRegistry sessions,
        LatticeServerToolRegistry tools,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (request.Messages is null || request.Messages.Count == 0)
        {
            return OpenAiError.BadRequest("The messages field must contain at least one message.");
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

        if (!OpenAiConversationContextBuilder.TryCreate(
                request.Messages,
                tools,
                out var conversationContext,
                out var observationError))
        {
            return OpenAiError.BadRequest(observationError!);
        }

        var completionId = $"chatcmpl-{Guid.NewGuid():N}";
        var created = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var model = string.IsNullOrWhiteSpace(request.Model)
            ? OpenAiChatCompletionApi.DefaultModel
            : request.Model;
        var continuedToolCall = OpenAiToolCallContinuation.TryContinueToolCallConversation(
            request,
            tools,
            conversationContext,
            out var continuationError);

        if (continuationError is not null)
        {
            return OpenAiError.BadRequest(continuationError);
        }

        if (continuedToolCall is not null && continuedToolCall.ToolCalls.Count > 0)
        {
            return await CreateToolCallResponseAsync(
                context,
                completionId,
                created,
                model,
                continuedToolCall.ToolCalls,
                OpenAiCompletionFormatter.FormatToolContinuationTrace(
                    continuedToolCall.ConsumedFunctionNames,
                    continuedToolCall.ToolCalls),
                request.Stream,
                cancellationToken);
        }

        if (continuedToolCall is not null && request.Lattice is null)
        {
            return await CreateCompletionResponseAsync(
                context,
                completionId,
                created,
                model,
                OpenAiCompletionFormatter.FormatConsumedToolResultTrace(
                    continuedToolCall.ConsumedFunctionNames),
                continuedToolCall.Content ?? string.Empty,
                null,
                request.Stream,
                cancellationToken);
        }

        string? toolChoiceError = null;
        var toolCalls = continuedToolCall is null
            ? OpenAiToolCallResolver.TryCreateToolCalls(
                request,
                tools,
                userMessages[^1],
                conversationContext.LatestToolObservation,
                out toolChoiceError)
            : null;

        if (toolChoiceError is not null)
        {
            return OpenAiError.BadRequest(toolChoiceError);
        }

        if (toolCalls is { Count: > 0 })
        {
            return await CreateToolCallResponseAsync(
                context,
                completionId,
                created,
                model,
                toolCalls,
                OpenAiCompletionFormatter.FormatToolCallTrace(toolCalls),
                request.Stream,
                cancellationToken);
        }

        var execution = await OpenAiChatCompletionSessionRunner.RunAsync(
            request,
            request.Messages,
            sessions,
            tools,
            conversationContext,
            continuedToolCall,
            cancellationToken);

        if (!execution.IsSuccess)
        {
            return OpenAiError.BadRequest(
                execution.Error ?? "The chat completion could not be processed.");
        }

        var reasoning = execution.CompletedToolReasoning ??
            OpenAiCompletionFormatter.FormatExecutionTrace(execution.LastTurn);
        var content = execution.CompletedToolContent ??
            OpenAiCompletionFormatter.FormatResponse(execution.LastTurn);

        return await CreateCompletionResponseAsync(
            context,
            completionId,
            created,
            model,
            reasoning,
            content,
            execution.AcceptanceCriteriaEvaluation,
            request.Stream,
            cancellationToken);
    }

    private static async Task<IResult> CreateToolCallResponseAsync(
        HttpContext context,
        string completionId,
        long created,
        string model,
        IReadOnlyList<OpenAiFunctionToolCall> toolCalls,
        string reasoning,
        bool stream,
        CancellationToken cancellationToken)
    {
        if (stream)
        {
            await OpenAiCompletionStreamWriter.WriteToolCallStreamAsync(
                context,
                completionId,
                created,
                model,
                toolCalls,
                reasoning,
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
                        content = (string?)null,
                        reasoning_content = reasoning,
                        tool_calls = toolCalls
                    },
                    finish_reason = "tool_calls"
                }
            }
        });
    }

    private static async Task<IResult> CreateCompletionResponseAsync(
        HttpContext context,
        string completionId,
        long created,
        string model,
        string reasoning,
        string content,
        LatticeAcceptanceCriteriaEvaluation? acceptanceCriteriaEvaluation,
        bool stream,
        CancellationToken cancellationToken)
    {
        if (stream)
        {
            await OpenAiCompletionStreamWriter.WriteStreamAsync(
                context,
                completionId,
                created,
                model,
                reasoning,
                content,
                acceptanceCriteriaEvaluation,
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
                        reasoning_content = reasoning,
                        content,
                        acceptance_criteria = acceptanceCriteriaEvaluation
                    },
                    finish_reason = "stop"
                }
            }
        });
    }
}
