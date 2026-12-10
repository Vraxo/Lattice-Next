using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>
/// Builds the ordinal keys the beam search uses to break score ties, so that two runs over the same
/// grammar and bindings always keep the same states. Ordering only: it does not score or search.
/// </summary>
internal static class SequenceSearchKeys
{
    internal static string ForTokens(ImmutableArray<string> tokens) =>
        string.Join("\u001f", tokens);

    internal static string ForPending(ImmutableArray<SequenceSymbol> symbols) =>
        string.Join(
            "\u001f",
            symbols.Select(symbol => $"{(int)symbol.Kind}:{symbol.Value}"));
}
