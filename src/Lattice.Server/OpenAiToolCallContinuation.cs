using System.Collections.Immutable;
using System.Text.Json;
using Lattice.Client;
using Lattice.Core.Context;
using Lattice.Core.Intelligence;
using Lattice.Core.Tools;
using Lattice.Core.Verification;
using Lattice.Runtime;

namespace Lattice.Server;

internal static class OpenAiToolCallContinuation
{
    internal static OpenAiToolContinuation? TryContinueToolCallConversation(
        OpenAiChatCompletionRequest request,
        LatticeServerToolRegistry tools,
        ConversationContext conversationContext,
        out string? error)
    {
        error = null;

        var messages = request.Messages!;
        var latestUserIndex = messages.FindLastIndex(message =>
            string.Equals(message.Role, "user", StringComparison.OrdinalIgnoreCase));

        if (latestUserIndex < 0)
        {
            return null;
        }

        var latestUserInput = messages[latestUserIndex].GetText();
        var assistantToolCallMessages = messages
            .Skip(latestUserIndex + 1)
            .Where(message =>
                string.Equals(message.Role, "assistant", StringComparison.OrdinalIgnoreCase) &&
                message.ToolCalls.ValueKind == JsonValueKind.Array &&
                message.ToolCalls.GetArrayLength() > 0)
            .ToArray();

        if (assistantToolCallMessages.Length == 0)
        {
            return null;
        }

        if (request.Tools.ValueKind != JsonValueKind.Array ||
            request.Tools.GetArrayLength() == 0)
        {
            error = "Tool-call history cannot be continued unless the client advertises the matching functions.";
            return null;
        }

        if (!OpenAiToolCallResolver.TryGetToolChoice(
                request.ToolChoice,
                out _,
                out var forcedFunctionName,
                out error))
        {
            return null;
        }

        var toolsDisabled = string.Equals(
            request.ToolChoice.ValueKind == JsonValueKind.String
                ? request.ToolChoice.GetString()
                : null,
            "none",
            StringComparison.OrdinalIgnoreCase);

        if (!OpenAiConversationContextBuilder.TryCreate(
                messages.Take(latestUserIndex).ToArray(),
                tools,
                out var priorConversationContext,
                out error))
        {
            return null;
        }

        var clauses = OpenAiToolCallResolver.SplitExplicitRequests(
            latestUserInput,
            tools,
            priorConversationContext.LatestToolObservation);

        if (clauses.Count == 0)
        {
            error = "The user request associated with the tool-call history is empty.";
            return null;
        }

        var pendingIntents = new List<PendingOpenAiToolIntent>(clauses.Count);

        for (var index = 0; index < clauses.Count; index++)
        {
            var resolution = tools.Resolve(
                clauses[index],
                priorConversationContext.LatestToolObservation);

            if (!resolution.IsResolved || resolution.Intent is null)
            {
                error = "The assistant tool-call history could not be matched to one unambiguous manifest intent per request.";
                return null;
            }

            if (!TryPrepareToolIntent(
                    request,
                    tools,
                    resolution.Intent,
                    forcedFunctionName,
                    out var functionName,
                    out error))
            {
                return null;
            }

            pendingIntents.Add(new PendingOpenAiToolIntent(
                index,
                resolution.Intent,
                functionName));
        }

        var completedResponses = new Dictionary<int, string>();
        var progressedClauses = new HashSet<int>();
        var consumedFunctionNames = new List<string>();

        foreach (var assistantMessage in assistantToolCallMessages)
        {
            foreach (var callElement in assistantMessage.ToolCalls.EnumerateArray())
            {
                if (!TryReadFunctionToolCall(callElement, out var call))
                {
                    error = "Assistant tool-call history contains an invalid function call.";
                    return null;
                }

                var observation = conversationContext.ToolObservations.FirstOrDefault(item =>
                    string.Equals(item.ToolCallId, call!.Id, StringComparison.Ordinal));

                if (observation is null)
                {
                    error = "Every assistant function call must have a matching client tool result before Lattice can continue.";
                    return null;
                }

                var pendingIndex = pendingIntents.FindIndex(candidate =>
                    string.Equals(candidate.FunctionName, call!.FunctionName, StringComparison.OrdinalIgnoreCase) &&
                    JsonArgumentsMatch(candidate.Intent.ArgumentsJson, call.ArgumentsJson));

                if (pendingIndex < 0)
                {
                    error = "The returned tool call does not match the manifest intent and arguments resolved from the user's request.";
                    return null;
                }

                var pending = pendingIntents[pendingIndex];

                if (!string.Equals(observation.ToolId, pending.Intent.ToolId, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrWhiteSpace(observation.FunctionName) &&
                     !string.Equals(observation.FunctionName, pending.FunctionName, StringComparison.OrdinalIgnoreCase)))
                {
                    error = "The tool result provenance does not match the pending manifest intent.";
                    return null;
                }

                pendingIntents.RemoveAt(pendingIndex);
                progressedClauses.Add(pending.ClauseIndex);
                consumedFunctionNames.Add(pending.FunctionName);

                var response = pending.Intent.FormatResponse(observation);
                var nextIntent = toolsDisabled
                    ? null
                    : pending.Intent.Continue?.Invoke(observation);

                if (nextIntent is not null)
                {
                    if (!TryPrepareToolIntent(
                            request,
                            tools,
                            nextIntent,
                            forcedFunctionName,
                            out var nextFunctionName,
                            out error))
                    {
                        return null;
                    }

                    pendingIntents.Add(new PendingOpenAiToolIntent(
                        pending.ClauseIndex,
                        nextIntent,
                        nextFunctionName));

                    continue;
                }

                if (!toolsDisabled && pending.Intent.Continue is not null)
                {
                    response = $"{response} I couldn't continue the requested sequence because the tool result did not provide a supported value for its next step.";
                }
                else if (toolsDisabled && pending.Intent.Continue is not null)
                {
                    response = $"{response} No further tool step was run because tool use was disabled for this response.";
                }

                completedResponses[pending.ClauseIndex] = response;
            }
        }

        if (pendingIntents.Any(intent => !progressedClauses.Contains(intent.ClauseIndex)))
        {
            error = "The assistant tool-call history is incomplete; each initial function call must be returned with its matching tool result.";
            return null;
        }

        var nextToolCalls = pendingIntents
            .Select(pending => new OpenAiFunctionToolCall(
                $"call_{Guid.NewGuid():N}",
                "function",
                new OpenAiFunctionCall(
                    pending.FunctionName,
                    pending.Intent.ArgumentsJson)))
            .ToArray();

        if (nextToolCalls.Length > 0)
        {
            return new OpenAiToolContinuation(
                nextToolCalls,
                null,
                consumedFunctionNames.ToArray());
        }

        var content = string.Join(
            Environment.NewLine,
            completedResponses
                .OrderBy(pair => pair.Key)
                .Select(pair => pair.Value));

        return new OpenAiToolContinuation(
            Array.Empty<OpenAiFunctionToolCall>(),
            content,
            consumedFunctionNames.ToArray());
    }

    private static bool TryPrepareToolIntent(
        OpenAiChatCompletionRequest request,
        LatticeServerToolRegistry tools,
        ToolIntent intent,
        string? forcedFunctionName,
        out string functionName,
        out string? error)
    {
        functionName = string.Empty;
        error = null;

        var descriptor = tools.GetDescriptor(intent.ToolId);

        if (descriptor is null)
        {
            error = "The resolved manifest tool is no longer available.";
            return false;
        }

        if (forcedFunctionName is not null &&
            !string.Equals(forcedFunctionName, descriptor.Id, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(forcedFunctionName, descriptor.Name, StringComparison.OrdinalIgnoreCase))
        {
            error = "A continued tool intent does not match the function required by tool_choice.";
            return false;
        }

        if (!OpenAiFunctionSchemaValidator.TryGetAdvertisedFunctionName(
                request.Tools,
                descriptor,
                intent.ArgumentsJson,
                out functionName))
        {
            error = "Every continued function must be advertised with a compatible parameter schema.";
            return false;
        }

        return true;
    }

    private static bool TryReadFunctionToolCall(
        JsonElement element,
        out ParsedOpenAiFunctionToolCall? call)
    {
        call = null;

        if (element.ValueKind != JsonValueKind.Object ||
            !element.TryGetProperty("id", out var id) ||
            id.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(id.GetString()) ||
            !element.TryGetProperty("type", out var type) ||
            type.ValueKind != JsonValueKind.String ||
            !string.Equals(type.GetString(), "function", StringComparison.OrdinalIgnoreCase) ||
            !element.TryGetProperty("function", out var function) ||
            function.ValueKind != JsonValueKind.Object ||
            !function.TryGetProperty("name", out var name) ||
            name.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(name.GetString()) ||
            !function.TryGetProperty("arguments", out var arguments) ||
            arguments.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(arguments.GetString()))
        {
            return false;
        }

        call = new ParsedOpenAiFunctionToolCall(
            id.GetString()!,
            name.GetString()!,
            arguments.GetString()!);
        return true;
    }

    private static bool JsonArgumentsMatch(string expectedJson, string suppliedJson)
    {
        try
        {
            using var expected = JsonDocument.Parse(expectedJson);
            using var supplied = JsonDocument.Parse(suppliedJson);
            return JsonValuesEqual(expected.RootElement, supplied.RootElement);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool JsonValuesEqual(JsonElement left, JsonElement right)
    {
        if (left.ValueKind != right.ValueKind)
        {
            return false;
        }

        switch (left.ValueKind)
        {
            case JsonValueKind.Object:
            {
                var leftProperties = left.EnumerateObject()
                    .OrderBy(property => property.Name, StringComparer.Ordinal)
                    .ToArray();
                var rightProperties = right.EnumerateObject()
                    .OrderBy(property => property.Name, StringComparer.Ordinal)
                    .ToArray();

                return leftProperties.Length == rightProperties.Length &&
                    leftProperties.Zip(rightProperties).All(pair =>
                        string.Equals(pair.First.Name, pair.Second.Name, StringComparison.Ordinal) &&
                        JsonValuesEqual(pair.First.Value, pair.Second.Value));
            }

            case JsonValueKind.Array:
            {
                var leftItems = left.EnumerateArray().ToArray();
                var rightItems = right.EnumerateArray().ToArray();

                return leftItems.Length == rightItems.Length &&
                    leftItems.Zip(rightItems).All(pair =>
                        JsonValuesEqual(pair.First, pair.Second));
            }

            case JsonValueKind.String:
                return string.Equals(left.GetString(), right.GetString(), StringComparison.Ordinal);

            case JsonValueKind.Number:
                return left.TryGetDecimal(out var leftDecimal) &&
                    right.TryGetDecimal(out var rightDecimal) &&
                    leftDecimal == rightDecimal;

            case JsonValueKind.True:
            case JsonValueKind.False:
            case JsonValueKind.Null:
            case JsonValueKind.Undefined:
                return true;

            default:
                return false;
        }
    }
}
