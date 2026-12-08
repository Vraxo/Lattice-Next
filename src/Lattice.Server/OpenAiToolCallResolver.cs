using System.Collections.Immutable;
using System.Text.Json;
using Lattice.Client;
using Lattice.Core.Context;
using Lattice.Core.Intelligence;
using Lattice.Core.Tools;
using Lattice.Core.Verification;
using Lattice.Runtime;

namespace Lattice.Server;

internal static class OpenAiToolCallResolver
{
    internal static IReadOnlyList<OpenAiFunctionToolCall>? TryCreateToolCalls(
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
        var clauses = SplitExplicitRequests(input, tools, latestObservation);

        if (clauses.Count == 0)
        {
            return null;
        }

        var calls = new List<OpenAiFunctionToolCall>(clauses.Count);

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

            if (!OpenAiFunctionSchemaValidator.TryGetAdvertisedFunctionName(
                request.Tools,
                descriptor,
                resolution.Intent.ArgumentsJson,
                out var functionName))
            {
                if (requiresTool || IsFunctionNameAdvertised(request.Tools, descriptor))
                {
                    error =
                        $"The function '{descriptor.Id}' was advertised, but its parameter schema is incompatible with the resolved arguments.";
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

    internal static IReadOnlyList<string> SplitExplicitRequests(
        string input,
        LatticeServerToolRegistry tools,
        ToolObservation? latestObservation)
    {
        return Split(input);

        List<string> Split(string value)
        {
            var candidate = value.Trim();

            for (var index = 0; index < value.Length; index++)
            {
                if (value[index] != ';' && value[index] != '\r' && value[index] != '\n')
                {
                    continue;
                }

                var left = value[..index].Trim();
                var right = value[(index + 1)..].Trim();

                // A separator is explicit when the text before it is already a complete
                // manifest request. The remaining text is kept as another clause even if
                // it is unrecognized, so the caller can reject the whole request rather
                // than partially emitting calls. Punctuation-only tails are not clauses.
                if (left.Length == 0 ||
                    right.Length == 0 ||
                    !right.Any(char.IsLetterOrDigit) ||
                    !tools.Resolve(left, latestObservation).IsResolved)
                {
                    continue;
                }

                return [left, .. Split(right)];
            }

            return [candidate];
        }
    }

    internal static bool TryGetToolChoice(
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

    private static bool IsFunctionNameAdvertised(
        JsonElement tools,
        ToolDescriptor descriptor)
    {
        if (tools.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        return tools.EnumerateArray().Any(tool =>
            tool.ValueKind == JsonValueKind.Object &&
            tool.TryGetProperty("type", out var type) &&
            type.ValueKind == JsonValueKind.String &&
            string.Equals(type.GetString(), "function", StringComparison.OrdinalIgnoreCase) &&
            tool.TryGetProperty("function", out var function) &&
            function.ValueKind == JsonValueKind.Object &&
            function.TryGetProperty("name", out var name) &&
            name.ValueKind == JsonValueKind.String &&
            (string.Equals(name.GetString(), descriptor.Id, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(name.GetString(), descriptor.Name, StringComparison.OrdinalIgnoreCase)));
    }
}
