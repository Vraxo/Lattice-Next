using System.Collections.Immutable;

namespace Lattice.Core.Generation;

internal static class SemanticFactValueReader
{
    internal static readonly char[] LiteralEntryTrimCharacters = ['{', '}', '\'', '"', ',', '.', ':', ';', ' '];

    /// <summary>Reads one captured name from a fact, trimmed of the punctuation a sentence leaves behind.</summary>
    internal static string? ReadName(SequenceSemanticFact fact, string valueId)
    {
        if (!fact.Values.TryGetValue(valueId, out var value) || string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var name = value.Trim().Trim(LiteralEntryTrimCharacters);
        return name.Length == 0 ? null : name;
    }

    internal static bool TryGetCollection(
        SequenceSemanticFact fact,
        string valueId,
        out ImmutableArray<string> values)
    {
        if (fact.Collections.TryGetValue(valueId, out values))
        {
            return true;
        }

        if (fact.Values.TryGetValue(valueId, out var single))
        {
            values = [single];
            return true;
        }

        values = ImmutableArray<string>.Empty;
        return false;
    }

    internal static ImmutableArray<int> GetCollectionPositions(
        SequenceSemanticFact fact,
        string valueId,
        int count)
    {
        if (fact.CollectionPositions is not null &&
            fact.CollectionPositions.TryGetValue(valueId, out var positions) &&
            positions.Length == count)
        {
            return positions;
        }

        return Enumerable.Range(0, count).ToImmutableArray();
    }

    internal static bool TryGetNames(
        SequenceSemanticFact fact,
        out ImmutableArray<string> values)
    {
        if (fact.Values.TryGetValue("name", out var value))
        {
            values = [value];
            return true;
        }

        return fact.Collections.TryGetValue("name", out values);
    }

    internal static bool TryGetExpressions(
        SequenceSemanticFact fact,
        string valueId,
        out ImmutableArray<SemanticExpression> expressions)
    {
        if (fact.Expressions.TryGetValue(valueId, out var expression))
        {
            expressions = [expression];
            return true;
        }

        return fact.ExpressionCollections.TryGetValue(valueId, out expressions);
    }
}
