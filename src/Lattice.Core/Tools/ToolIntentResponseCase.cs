using System.Collections.Immutable;

namespace Lattice.Core.Tools;

/// <summary>
/// A manifest-declared response template selected when every scalar observation property
/// matches its expected string value.
/// </summary>
public sealed record ToolIntentResponseCase(
    ImmutableDictionary<string, string> Conditions,
    string ResponseTemplate);
