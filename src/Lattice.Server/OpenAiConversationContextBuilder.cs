using System.Collections.Immutable;
using System.Text.Json;
using Lattice.Client;
using Lattice.Core.Context;
using Lattice.Core.Intelligence;
using Lattice.Core.Tools;
using Lattice.Core.Verification;
using Lattice.Runtime;

namespace Lattice.Server;

internal static class OpenAiConversationContextBuilder
{
    internal static bool TryCreate(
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
}
