namespace Lattice.Server;

internal sealed record OpenAiFunctionToolCall(
    string Id,
    string Type,
    OpenAiFunctionCall Function);
