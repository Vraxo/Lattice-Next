using System.Text.Json;
using System.Text.Json.Serialization;
using Lattice.Client;
using Lattice.Core.Context;
using Lattice.Core.Tools;
using Lattice.Runtime;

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

        if (!TryGetToolObservationContext(
            request.Messages,
            tools,
            out var conversationContext,
            out var observationError))
        {
            return OpenAiError.BadRequest(observationError!);
        }

        var completionId = $"chatcmpl-{Guid.NewGuid():N}";
        var created = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var model = string.IsNullOrWhiteSpace(request.Model) ? DefaultModel : request.Model;
        var toolCalls = TryCreateToolCalls(
            request,
            tools,
            userMessages[^1],
            conversationContext.LatestToolObservation,
            out var toolChoiceError);

        if (toolChoiceError is not null)
        {
            return OpenAiError.BadRequest(toolChoiceError);
        }

        if (toolCalls is { Count: > 0 })
        {
            var toolCallTrace = FormatToolCallTrace(toolCalls);

            if (request.Stream)
            {
                await WriteToolCallStreamAsync(
                    context,
                    completionId,
                    created,
                    model,
                    toolCalls,
                    toolCallTrace,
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
                            reasoning_content = toolCallTrace,
                            tool_calls = toolCalls
                        },
                        finish_reason = "tool_calls"
                    }
                }
            });
        }

        await using var session = await sessions.CreateAsync(cancellationToken);
        LatticeTurnResult? lastTurn = null;
        var turnHistory = new List<LatticeTurnResult>();

        foreach (var message in request.Messages)
        {
            if (string.Equals(message.Role, "user", StringComparison.OrdinalIgnoreCase))
            {
                var userInput = message.GetText();

                if (string.IsNullOrWhiteSpace(userInput))
                {
                    continue;
                }

                lastTurn = await session.SubmitAsync(userInput, cancellationToken);
                turnHistory.Add(lastTurn);

                if (!lastTurn.IsSuccess)
                {
                    break;
                }

                continue;
            }

            if (!string.Equals(message.Role, "tool", StringComparison.OrdinalIgnoreCase) ||
                session is not ILatticeToolObservationEvidenceSession evidenceSession)
            {
                continue;
            }

            var observation = conversationContext.ToolObservations.FirstOrDefault(item =>
                string.Equals(item.ToolCallId, message.ToolCallId, StringComparison.Ordinal));

            if (observation is null)
            {
                continue;
            }

            var descriptor = tools.GetDescriptor(observation.ToolId);

            if (descriptor is null ||
                descriptor.ObservationBindings.IsDefaultOrEmpty ||
                !ToolObservationEvidenceParser.TryCreateBound(
                    observation,
                    descriptor,
                    out var semanticEvidence))
            {
                continue;
            }

            await evidenceSession.AddToolObservationEvidenceAsync(
                semanticEvidence,
                cancellationToken);
        }

        var content = FormatResponse(lastTurn);
        var reasoning = FormatExecutionTrace(turnHistory);

        if (request.Stream)
        {
            await WriteStreamAsync(
                context,
                completionId,
                created,
                model,
                reasoning,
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
                        reasoning_content = reasoning,
                        content
                    },
                    finish_reason = "stop"
                }
            }
        });
    }

    private static bool TryGetToolObservationContext(
        IReadOnlyList<OpenAiChatMessage> messages,
        LatticeServerToolRegistry tools,
        out ConversationContext conversationContext,
        out string? error)
    {
        conversationContext = new ConversationContext();
        error = null;
        var pendingCalls = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var message in messages)
        {
            if (string.Equals(message.Role, "assistant", StringComparison.OrdinalIgnoreCase))
            {
                if (message.ToolCalls.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var call in message.ToolCalls.EnumerateArray())
                {
                    if (call.ValueKind != JsonValueKind.Object ||
                        !call.TryGetProperty("id", out var id) ||
                        id.ValueKind != JsonValueKind.String ||
                        string.IsNullOrWhiteSpace(id.GetString()) ||
                        !call.TryGetProperty("type", out var type) ||
                        type.ValueKind != JsonValueKind.String ||
                        !string.Equals(type.GetString(), "function", StringComparison.OrdinalIgnoreCase) ||
                        !call.TryGetProperty("function", out var function) ||
                        function.ValueKind != JsonValueKind.Object ||
                        !function.TryGetProperty("name", out var name) ||
                        name.ValueKind != JsonValueKind.String ||
                        string.IsNullOrWhiteSpace(name.GetString()) ||
                        !pendingCalls.TryAdd(id.GetString()!, name.GetString()!))
                    {
                        error = "Assistant tool-call history contains an invalid or duplicate function call.";
                        return false;
                    }
                }

                continue;
            }

            if (!string.Equals(message.Role, "tool", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(message.ToolCallId) ||
                !pendingCalls.TryGetValue(message.ToolCallId, out var functionName))
            {
                error = "A tool result must reference a preceding assistant tool call.";
                return false;
            }

            if (!string.IsNullOrWhiteSpace(message.Name) &&
                !string.Equals(message.Name, functionName, StringComparison.OrdinalIgnoreCase))
            {
                error = "A tool result name does not match its assistant tool call.";
                return false;
            }

            var descriptor = tools.GetDescriptorByFunctionName(functionName);

            if (descriptor is null)
            {
                error = "The tool result refers to a function that is not available in the server manifest.";
                return false;
            }

            var result = message.GetText();

            if (string.IsNullOrWhiteSpace(result))
            {
                error = "Tool result content must not be empty.";
                return false;
            }

            conversationContext.Observe(new ToolObservation(
                descriptor.Id,
                result,
                message.ToolCallId,
                functionName));
            pendingCalls.Remove(message.ToolCallId);
        }

        return true;
    }

    private static IReadOnlyList<OpenAiFunctionToolCall>? TryCreateToolCalls(
        OpenAiChatCompletionRequest request,
        LatticeServerToolRegistry tools,
        string input,
        ToolObservation? latestObservation,
        out string? error)
    {
        error = null;

        if (!TryGetToolChoice(request.ToolChoice, out var requiresTool, out var forcedFunctionName, out error))
        {
            return null;
        }

        if (string.Equals(request.ToolChoice.ValueKind == JsonValueKind.String
                ? request.ToolChoice.GetString()
                : null,
            "none",
            StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (request.Tools.ValueKind != JsonValueKind.Array ||
            request.Tools.GetArrayLength() == 0)
        {
            if (requiresTool)
            {
                error = "tool_choice requires a function, but no tools were advertised.";
            }

            return null;
        }

        // Only explicit separators establish independent requests. Conjunctions and
        // other natural-language phrasing remain a single intent and are never guessed apart.
        var clauses = input
            .Split([';', '\r', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        if (clauses.Length == 0)
        {
            return null;
        }

        var calls = new List<OpenAiFunctionToolCall>(clauses.Length);

        foreach (var clause in clauses)
        {
            var resolution = tools.Resolve(clause, latestObservation);

            if (!resolution.IsResolved || resolution.Intent is null)
            {
                if (requiresTool)
                {
                    error = resolution.Status == Lattice.Core.Intelligence.ToolIntentResolutionStatus.Ambiguous
                        ? "tool_choice requires an unambiguous intent for every explicitly separated request."
                        : "tool_choice requires a matching manifest intent for every explicitly separated request.";
                }

                return null;
            }

            var descriptor = tools.GetDescriptor(resolution.Intent.ToolId);

            if (descriptor is null)
            {
                if (requiresTool)
                {
                    error = "The recognized tool is not available.";
                }

                return null;
            }

            if (forcedFunctionName is not null &&
                !string.Equals(forcedFunctionName, descriptor.Id, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(forcedFunctionName, descriptor.Name, StringComparison.OrdinalIgnoreCase))
            {
                error = "A recognized intent does not match the function required by tool_choice.";
                return null;
            }

            if (!TryGetAdvertisedFunctionName(
                request.Tools,
                descriptor,
                resolution.Intent.ArgumentsJson,
                out var functionName))
            {
                if (requiresTool)
                {
                    error = "Every recognized function must be advertised with a compatible parameter schema.";
                }

                return null;
            }

            calls.Add(new OpenAiFunctionToolCall(
                $"call_{Guid.NewGuid():N}",
                "function",
                new OpenAiFunctionCall(functionName, resolution.Intent.ArgumentsJson)));
        }

        return calls;
    }

    private static bool TryGetToolChoice(
        JsonElement toolChoice,
        out bool requiresTool,
        out string? forcedFunctionName,
        out string? error)
    {
        requiresTool = false;
        forcedFunctionName = null;
        error = null;

        if (toolChoice.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return true;
        }

        if (toolChoice.ValueKind == JsonValueKind.String)
        {
            var choice = toolChoice.GetString();

            if (string.Equals(choice, "required", StringComparison.OrdinalIgnoreCase))
            {
                requiresTool = true;
                return true;
            }

            if (string.Equals(choice, "auto", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(choice, "none", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            error = "tool_choice must be 'none', 'auto', 'required', or a function choice object.";
            return false;
        }

        if (toolChoice.ValueKind != JsonValueKind.Object ||
            !toolChoice.TryGetProperty("type", out var type) ||
            type.ValueKind != JsonValueKind.String ||
            !string.Equals(type.GetString(), "function", StringComparison.OrdinalIgnoreCase) ||
            !toolChoice.TryGetProperty("function", out var function) ||
            function.ValueKind != JsonValueKind.Object ||
            !function.TryGetProperty("name", out var name) ||
            name.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(name.GetString()))
        {
            error = "tool_choice function objects must include type 'function' and a non-empty function.name.";
            return false;
        }

        requiresTool = true;
        forcedFunctionName = name.GetString();
        return true;
    }

    private static bool TryGetAdvertisedFunctionName(
        JsonElement tools,
        ToolDescriptor descriptor,
        string argumentsJson,
        out string functionName)
    {
        functionName = string.Empty;

        foreach (var tool in tools.EnumerateArray())
        {
            if (tool.ValueKind != JsonValueKind.Object ||
                !tool.TryGetProperty("type", out var type) ||
                type.ValueKind != JsonValueKind.String ||
                !string.Equals(type.GetString(), "function", StringComparison.OrdinalIgnoreCase) ||
                !tool.TryGetProperty("function", out var function) ||
                function.ValueKind != JsonValueKind.Object ||
                !function.TryGetProperty("name", out var name) ||
                name.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            var candidate = name.GetString();

            if (!string.Equals(candidate, descriptor.Id, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(candidate, descriptor.Name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!function.TryGetProperty("parameters", out var parameters) ||
                !MatchesAdvertisedSchema(parameters, descriptor, argumentsJson))
            {
                return false;
            }

            functionName = candidate!;
            return true;
        }

        return false;
    }

    private static bool MatchesAdvertisedSchema(
        JsonElement schema,
        ToolDescriptor descriptor,
        string argumentsJson)
    {
        if (schema.ValueKind != JsonValueKind.Object ||
            !schema.TryGetProperty("type", out var schemaType) ||
            schemaType.ValueKind != JsonValueKind.String ||
            schemaType.GetString() != "object" ||
            !schema.TryGetProperty("properties", out var properties) ||
            properties.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var requiredNames = new HashSet<string>(StringComparer.Ordinal);

        if (schema.TryGetProperty("required", out var required))
        {
            if (required.ValueKind != JsonValueKind.Array)
            {
                return false;
            }

            foreach (var item in required.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String ||
                    !requiredNames.Add(item.GetString()!))
                {
                    return false;
                }
            }
        }

        foreach (var input in descriptor.Inputs)
        {
            if (!properties.TryGetProperty(input.Name, out var property) ||
                property.ValueKind != JsonValueKind.Object ||
                !property.TryGetProperty("type", out var propertyType) ||
                propertyType.ValueKind != JsonValueKind.String ||
                propertyType.GetString() != GetJsonSchemaType(input.Type) ||
                (input.Required && !requiredNames.Contains(input.Name)))
            {
                return false;
            }
        }

        foreach (var requiredName in requiredNames)
        {
            if (!properties.TryGetProperty(requiredName, out _))
            {
                return false;
            }
        }

        using var arguments = JsonDocument.Parse(argumentsJson);

        if (arguments.RootElement.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        foreach (var argument in arguments.RootElement.EnumerateObject())
        {
            if (!properties.TryGetProperty(argument.Name, out var property) ||
                !property.TryGetProperty("type", out var propertyType) ||
                propertyType.ValueKind != JsonValueKind.String ||
                !MatchesJsonSchemaValue(argument.Value, propertyType.GetString()))
            {
                return false;
            }
        }

        foreach (var requiredName in requiredNames)
        {
            if (!arguments.RootElement.TryGetProperty(requiredName, out _))
            {
                return false;
            }
        }

        return true;
    }

    private static string GetJsonSchemaType(ToolInputType type) =>
        type switch
        {
            ToolInputType.String => "string",
            ToolInputType.Number => "number",
            ToolInputType.Boolean => "boolean",
            _ => string.Empty
        };

    private static bool MatchesJsonSchemaValue(JsonElement value, string? type) =>
        type switch
        {
            "string" => value.ValueKind == JsonValueKind.String,
            "number" => value.ValueKind == JsonValueKind.Number,
            "integer" => value.ValueKind == JsonValueKind.Number &&
                         value.TryGetInt64(out _),
            "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            "object" => value.ValueKind == JsonValueKind.Object,
            "array" => value.ValueKind == JsonValueKind.Array,
            _ => false
        };

    private static string FormatExecutionTrace(IReadOnlyList<LatticeTurnResult> turns)
    {
        var entries = turns
            .Where(turn => turn.IsSuccess)
            .SelectMany(turn => turn.Utterances)
            .Select(FormatExecutionTraceEntry)
            .Where(entry => !string.IsNullOrWhiteSpace(entry));

        return string.Join(Environment.NewLine, entries);
    }

    private static string FormatExecutionTraceEntry(LatticeUtteranceResult utterance)
    {
        return utterance.Kind switch
        {
            LatticeUtteranceResultKind.StatementStored =>
                $"Stored {(utterance.EntryKind ?? LatticeKnowledgeEntryKind.Fact).ToString().ToLowerInvariant()}: {utterance.Meaning}",
            LatticeUtteranceResultKind.QuestionAnswered =>
                $"Evaluated the question against available evidence (supporting: {CountEvidence(utterance.SupportingEvidence)}, opposing: {CountEvidence(utterance.OpposingEvidence)}).",
            LatticeUtteranceResultKind.TaskCompleted =>
                "Matched and completed a supported task.",
            LatticeUtteranceResultKind.ObjectiveReceived or
            LatticeUtteranceResultKind.ObjectiveInformationReceived =>
                "Updated the active objective.",
            LatticeUtteranceResultKind.ClarificationRequired =>
                "A clarification is required before proceeding.",
            LatticeUtteranceResultKind.InformationUnavailable =>
                "No usable information was available for the request.",
            LatticeUtteranceResultKind.StatementRejected =>
                "The statement was rejected and was not stored.",
            LatticeUtteranceResultKind.UnsupportedQuestion =>
                "The question form is not currently supported.",
            _ => string.Empty
        };
    }

    private static int CountEvidence(System.Collections.Immutable.ImmutableArray<LatticeEvidence> evidence) =>
        evidence.IsDefault ? 0 : evidence.Length;

    private static string FormatToolCallTrace(IReadOnlyList<OpenAiFunctionToolCall> toolCalls)
    {
        var names = toolCalls
            .Select(call => call.Function.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase);

        return $"Resolved the request to manifest function(s): {string.Join(", ", names)}.";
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

        var hasQuestionAnswer = turn.Utterances.Any(utterance =>
            utterance.Kind == LatticeUtteranceResultKind.QuestionAnswered);

        var messages = turn.Utterances
            .Where(utterance =>
                !hasQuestionAnswer ||
                utterance.Kind != LatticeUtteranceResultKind.StatementStored)
            .Select(FormatUtterance)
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
        string reasoning,
        string content,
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
                        delta = new { },
                        finish_reason = "stop"
                    }
                }
            },
            cancellationToken);

        await CompleteStreamAsync(context, cancellationToken);
    }

    private static async Task WriteToolCallStreamAsync(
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
    [property: JsonPropertyName("tool_choice")] JsonElement ToolChoice = default);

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

internal sealed record OpenAiFunctionCall(
    string Name,
    string Arguments);

internal sealed record OpenAiFunctionToolCall(
    string Id,
    string Type,
    OpenAiFunctionCall Function);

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
