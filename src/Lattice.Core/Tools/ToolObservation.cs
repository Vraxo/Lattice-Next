namespace Lattice.Core.Tools;

public sealed record ToolObservation(
    string ToolId,
    string Content,
    string? ToolCallId = null,
    string? FunctionName = null);
