using System.Collections.Immutable;
using Lattice.Core.Tools;

namespace Lattice.Core.Intelligence;

public sealed record ToolIntentArgumentSource(
    string ArgumentName,
    string Reference,
    string ToolId,
    string? ToolCallId,
    string? FunctionName);

public sealed record ToolIntent(
    string ToolId,
    string ArgumentsJson,
    Func<ToolObservation, string> FormatResponse,
    Func<ToolObservation, ToolIntent?>? Continue = null)
{
    public ImmutableArray<ToolIntentArgumentSource> ArgumentSources { get; init; } =
        ImmutableArray<ToolIntentArgumentSource>.Empty;
}
