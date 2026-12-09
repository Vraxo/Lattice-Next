using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticFactValueReader;

namespace Lattice.Core.Generation;

/// <summary>
/// Reads the method-scoped entries of one class behaviour fact: the captured method names select the
/// entries, and every value id names one aligned column of that entry.
/// </summary>
internal static class SemanticFactEntryReader
{
    internal const string ScenarioMethodValueId = "method";

    internal static bool TryReadScopedEntries(
        SequenceSemanticFact? fact,
        string methodName,
        ImmutableArray<string> valueIds,
        out ImmutableArray<ImmutableArray<string>> entries,
        out string? error)
    {
        error = null;
        entries = ImmutableArray<ImmutableArray<string>>.Empty;
        if (fact is null)
        {
            return true;
        }

        if (!TryGetCollection(fact, ScenarioMethodValueId, out var owners))
        {
            error = "A generic class method behaviour requires the method it belongs to.";
            return false;
        }

        var columns = ImmutableArray.CreateBuilder<ImmutableArray<string>>(valueIds.Length);
        foreach (var valueId in valueIds)
        {
            if (!TryGetCollection(fact, valueId, out var column) || column.Length != owners.Length)
            {
                error = "A generic class method behaviour requires one aligned value per captured entry.";
                return false;
            }

            columns.Add(column);
        }

        var builder = ImmutableArray.CreateBuilder<ImmutableArray<string>>();
        for (var index = 0; index < owners.Length; index++)
        {
            if (!string.Equals(owners[index], methodName, StringComparison.Ordinal))
            {
                continue;
            }

            builder.Add(columns.Select(column => column[index]).ToImmutableArray());
        }

        entries = builder.ToImmutable();
        return true;
    }

    internal static bool TryGetOptionalCollection(
        SequenceSemanticFact fact,
        string valueId,
        out ImmutableArray<string> values)
    {
        values = ImmutableArray<string>.Empty;
        return !fact.Collections.ContainsKey(valueId) && !fact.Values.ContainsKey(valueId) ||
            TryGetCollection(fact, valueId, out values);
    }
}
