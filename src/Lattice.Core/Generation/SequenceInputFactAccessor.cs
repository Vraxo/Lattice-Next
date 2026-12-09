using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>Locates typed values inside extracted sequence input facts.</summary>
internal static class SequenceInputFactAccessor
{
    internal static bool TryGetValue(
        IReadOnlyDictionary<string, SequenceSemanticFact> facts,
        string? factId,
        string? valueId,
        out string value)
    {
        value = string.Empty;
        return factId is not null &&
            valueId is not null &&
            facts.TryGetValue(factId, out var fact) &&
            fact.Values.TryGetValue(valueId, out value!);
    }

    internal static bool TryGetExpression(
        IReadOnlyDictionary<string, SequenceSemanticFact> facts,
        string? factId,
        string? valueId,
        out SemanticExpression expression)
    {
        expression = null!;
        return factId is not null &&
            valueId is not null &&
            facts.TryGetValue(factId, out var fact) &&
            fact.Expressions.TryGetValue(valueId, out expression!) &&
            SemanticExpressionAnalysis.IsValid(expression);
    }

    internal static bool TryGetCollection(
        IReadOnlyDictionary<string, SequenceSemanticFact> facts,
        string? factId,
        string? valueId,
        out ImmutableArray<string> values)
    {
        values = ImmutableArray<string>.Empty;
        return factId is not null &&
            valueId is not null &&
            facts.TryGetValue(factId, out var fact) &&
            fact.Collections.TryGetValue(valueId, out values) &&
            !values.IsDefaultOrEmpty;
    }

    internal static bool TryGetExpressionCollection(
        IReadOnlyDictionary<string, SequenceSemanticFact> facts,
        string? factId,
        string? valueId,
        out ImmutableArray<SemanticExpression> expressions)
    {
        expressions = ImmutableArray<SemanticExpression>.Empty;
        return factId is not null &&
            valueId is not null &&
            facts.TryGetValue(factId, out var fact) &&
            fact.ExpressionCollections.TryGetValue(valueId, out expressions) &&
            !expressions.IsDefaultOrEmpty &&
            expressions.All(expression => SemanticExpressionAnalysis.IsValid(expression));
    }

    internal static bool TryGetCollectionLength(
        IReadOnlyDictionary<string, SequenceSemanticFact> facts,
        string? factId,
        string? valueId,
        out int length)
    {
        length = 0;
        if (factId is null || valueId is null || !facts.TryGetValue(factId, out var fact))
        {
            return false;
        }

        if (fact.Collections.TryGetValue(valueId, out var values))
        {
            length = values.Length;
            return !values.IsDefault;
        }

        if (fact.ExpressionCollections.TryGetValue(valueId, out var expressions))
        {
            length = expressions.Length;
            return !expressions.IsDefault;
        }

        return false;
    }

    internal static bool TryGetSemanticCollection(
        IReadOnlyDictionary<string, SequenceSemanticFact> facts,
        string factId,
        string valueId,
        out SemanticCollection collection)
    {
        collection = null!;
        return facts.TryGetValue(factId, out var fact) &&
            fact.SemanticCollections is not null &&
            fact.SemanticCollections.TryGetValue(valueId, out collection!);
    }
}
