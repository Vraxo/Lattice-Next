using System.Collections.Immutable;

namespace Lattice.Core.Tools;

public sealed record ToolIntentDefinition(
    string Pattern,
    ImmutableDictionary<string, ToolIntentBinding> Arguments,
    string ResponseTemplate)
{
    /// <summary>
    /// Optional response templates selected by exact scalar values in structured tool observations.
    /// More specific cases take precedence; ambiguous equally specific matches use the default response.
    /// </summary>
    public ImmutableArray<ToolIntentResponseCase> ResponseCases { get; init; } =
        ImmutableArray<ToolIntentResponseCase>.Empty;
}
