namespace Lattice.Server;

internal sealed record OpenAiToolContinuation(
    IReadOnlyList<OpenAiFunctionToolCall> ToolCalls,
    string? Content,
    IReadOnlyList<string> ConsumedFunctionNames);
