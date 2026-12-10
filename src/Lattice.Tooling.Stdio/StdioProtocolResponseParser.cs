using System.Text.Json;
using Lattice.Core.Tools;

namespace Lattice.Tooling.Stdio;

/// <summary>
/// Validates and reads the one-line JSON response an external stdio tool writes for an
/// execute request: protocol version, request id correlation, success status, and result.
/// </summary>
internal static class StdioProtocolResponseParser
{
    internal const int ProtocolVersion = 1;

    internal static ToolExecutionResult ParseResponse(
        string responseLine,
        string expectedRequestId)
    {
        try
        {
            using var document = JsonDocument.Parse(responseLine);
            var response = document.RootElement;

            if (response.ValueKind != JsonValueKind.Object ||
                !HasUniqueProperties(response))
            {
                return ToolExecutionResult.Failure("The external tool returned an invalid response object.");
            }

            if (!TryGetInteger(response, "protocolVersion", out var protocolVersion) ||
                protocolVersion != ProtocolVersion)
            {
                return ToolExecutionResult.Failure("The external tool response uses an unsupported protocol version.");
            }

            if (!TryGetString(response, "requestId", out var requestId) ||
                !string.Equals(requestId, expectedRequestId, StringComparison.Ordinal))
            {
                return ToolExecutionResult.Failure("The external tool response has an invalid request ID.");
            }

            if (!response.TryGetProperty("success", out var successValue) ||
                successValue.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                return ToolExecutionResult.Failure("The external tool response is missing its success status.");
            }

            if (!successValue.GetBoolean())
            {
                return ToolExecutionResult.Failure(
                    TryGetString(response, "error", out var error)
                        ? error!
                        : "The external tool reported a failure.");
            }

            if (!response.TryGetProperty("result", out var result))
            {
                return ToolExecutionResult.Failure("The external tool response is missing its result.");
            }

            return ToolExecutionResult.Success(
                result.ValueKind == JsonValueKind.String
                    ? result.GetString() ?? string.Empty
                    : result.GetRawText());
        }
        catch (JsonException)
        {
            return ToolExecutionResult.Failure("The external tool returned invalid JSON.");
        }
    }

    private static bool TryGetInteger(
        JsonElement element,
        string propertyName,
        out int value)
    {
        value = 0;

        return element.TryGetProperty(propertyName, out var property) &&
            property.ValueKind == JsonValueKind.Number &&
            property.TryGetInt32(out value);
    }

    private static bool TryGetString(
        JsonElement element,
        string propertyName,
        out string? value)
    {
        value = null;

        if (!element.TryGetProperty(propertyName, out var property) ||
            property.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        value = property.GetString();
        return !string.IsNullOrWhiteSpace(value);
    }

    private static bool HasUniqueProperties(JsonElement element)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach (var property in element.EnumerateObject())
        {
            if (!names.Add(property.Name))
            {
                return false;
            }
        }

        return true;
    }
}
