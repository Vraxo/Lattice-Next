namespace Lattice.Server;

internal sealed record ParsedOpenAiFunctionToolCall(
    string Id,
    string FunctionName,
    string ArgumentsJson);
