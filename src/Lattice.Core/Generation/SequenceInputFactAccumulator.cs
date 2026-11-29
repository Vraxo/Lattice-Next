using System.Collections.Immutable;
using Lattice.Core.Language;

namespace Lattice.Core.Generation;

internal sealed class SequenceInputFactAccumulator
{
    private sealed record CapturedValuePosition(
        int Position,
        int Order,
        int Index,
        string Value);

    private readonly Dictionary<string, Dictionary<string, (string Value, int Specificity)>> _extracted =
        new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, ImmutableArray<string>>> _collections =
        new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, SemanticCollection>> _semanticCollections =
        new(StringComparer.Ordinal);
    private readonly Dictionary<(string FactId, string ValueId), List<CapturedValuePosition>> _capturedValuePositions =
        new();
    private readonly HashSet<(string FactId, string ValueId)> _repeatedValuePositions = new();
    private int _captureOrder;

    public void EnsureFact(string factId)
    {
        if (!_extracted.ContainsKey(factId))
        {
            _extracted.Add(
                factId,
                new Dictionary<string, (string Value, int Specificity)>(StringComparer.Ordinal));
        }
    }

    public bool TryAddValue(
        string factId,
        string valueId,
        string value,
        int specificity,
        out string? error)
    {
        error = null;
        if (!_extracted.TryGetValue(factId, out var values))
        {
            values = new Dictionary<string, (string Value, int Specificity)>(StringComparer.Ordinal);
            _extracted.Add(factId, values);
        }

        if (!values.TryGetValue(valueId, out var existing))
        {
            values.Add(valueId, (value, specificity));
            return true;
        }

        if (specificity > existing.Specificity)
        {
            values[valueId] = (value, specificity);
            return true;
        }

        if (specificity == existing.Specificity &&
            !string.Equals(existing.Value, value, StringComparison.Ordinal))
        {
            error = $"Input rules produced conflicting values for semantic fact '{factId}'.";
            return false;
        }

        return true;
    }

    public bool TryAddCollection(
        string factId,
        string valueId,
        ImmutableArray<string> items,
        out string? error)
    {
        error = null;
        if (!_collections.TryGetValue(factId, out var values))
        {
            values = new Dictionary<string, ImmutableArray<string>>(StringComparer.Ordinal);
            _collections.Add(factId, values);
        }

        if (values.TryGetValue(valueId, out var existing))
        {
            if (!existing.SequenceEqual(items, StringComparer.Ordinal))
            {
                error = $"Input rules produced conflicting collections for semantic fact '{factId}'.";
                return false;
            }

            return true;
        }

        values.Add(valueId, items);
        return true;
    }

    public bool TryAppendCollection(
        string factId,
        string valueId,
        ImmutableArray<string> items,
        out string? error)
    {
        error = null;
        if (items.IsDefaultOrEmpty || items.Any(string.IsNullOrWhiteSpace))
        {
            error = $"Input rule produced an empty ordered collection for semantic fact '{factId}'.";
            return false;
        }

        if (!_collections.TryGetValue(factId, out var values))
        {
            values = new Dictionary<string, ImmutableArray<string>>(StringComparer.Ordinal);
            _collections.Add(factId, values);
        }

        values[valueId] = values.TryGetValue(valueId, out var existing)
            ? existing.AddRange(items)
            : items;
        return true;
    }

    public bool TryAddSemanticCollection(
        string factId,
        string valueId,
        SemanticCollection collection,
        bool append,
        out string? error)
    {
        error = null;
        if (!SemanticCollectionValidator.IsValid(collection))
        {
            error = $"Input rule produced an invalid semantic collection for fact '{factId}'.";
            return false;
        }

        if (!_semanticCollections.TryGetValue(factId, out var values))
        {
            values = new Dictionary<string, SemanticCollection>(StringComparer.Ordinal);
            _semanticCollections.Add(factId, values);
        }

        if (!values.TryGetValue(valueId, out var existing))
        {
            values.Add(valueId, collection);
            return true;
        }

        if (append)
        {
            var combined = new SemanticCollection(existing.Items.AddRange(collection.Items));
            if (!SemanticCollectionValidator.IsValid(combined))
            {
                error = $"Repeated input matches exceeded the supported semantic collection size for fact '{factId}'.";
                return false;
            }

            values[valueId] = combined;
            return true;
        }

        if (!existing.Items.SequenceEqual(collection.Items))
        {
            error = $"Input rules produced conflicting semantic collections for fact '{factId}'.";
            return false;
        }

        return true;
    }

    public void RegisterCapturedValuePosition(
        string factId,
        string valueId,
        int position,
        int index,
        string value,
        bool repeated)
    {
        var key = (factId, valueId);
        if (!_capturedValuePositions.TryGetValue(key, out var captured))
        {
            captured = [];
            _capturedValuePositions.Add(key, captured);
        }

        captured.Add(new CapturedValuePosition(position, _captureOrder++, index, value));
        if (repeated)
        {
            _repeatedValuePositions.Add(key);
        }
    }

    public ImmutableArray<SequenceSemanticFact> BuildFacts(
        string input,
        ImmutableArray<EnglishToken> tokens)
    {
        var valuePositions = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
        var collectionPositions = new Dictionary<string, Dictionary<string, ImmutableArray<int>>>(StringComparer.Ordinal);

        foreach (var (key, capturedPositions) in _capturedValuePositions)
        {
            var orderedPositions = capturedPositions
                .OrderBy(item => item.Position)
                .ThenBy(item => item.Order)
                .ThenBy(item => item.Index)
                .ToArray();

            if (_collections.TryGetValue(key.FactId, out var factCollections) &&
                factCollections.TryGetValue(key.ValueId, out var collectionItems))
            {
                if (_repeatedValuePositions.Contains(key))
                {
                    collectionItems = orderedPositions.Select(item => item.Value).ToImmutableArray();
                    factCollections[key.ValueId] = collectionItems;
                }

                var alignedPositions = orderedPositions.Length == collectionItems.Length
                    ? orderedPositions.Select(item => item.Position).ToImmutableArray()
                    : collectionItems.Select(_ => 0).ToImmutableArray();
                if (!collectionPositions.TryGetValue(key.FactId, out var factPositionValues))
                {
                    factPositionValues = new Dictionary<string, ImmutableArray<int>>(StringComparer.Ordinal);
                    collectionPositions.Add(key.FactId, factPositionValues);
                }

                factPositionValues[key.ValueId] = alignedPositions;
                continue;
            }

            if (_extracted.TryGetValue(key.FactId, out var factValues) &&
                factValues.TryGetValue(key.ValueId, out var selectedValue))
            {
                var matchingPositions = orderedPositions
                    .Where(item => string.Equals(item.Value, selectedValue.Value, StringComparison.Ordinal))
                    .ToArray();
                var selectedPosition = matchingPositions.Length > 0
                    ? matchingPositions[0].Position
                    : orderedPositions[0].Position;
                if (!valuePositions.TryGetValue(key.FactId, out var factValuePositions))
                {
                    factValuePositions = new Dictionary<string, int>(StringComparer.Ordinal);
                    valuePositions.Add(key.FactId, factValuePositions);
                }

                factValuePositions[key.ValueId] = selectedPosition;
            }
        }

        return _extracted
            .OrderBy(item => item.Key, StringComparer.Ordinal)
            .Select(item => new SequenceSemanticFact(
                item.Key,
                item.Value.ToImmutableDictionary(
                    value => value.Key,
                    value => value.Value.Value,
                    StringComparer.Ordinal))
            {
                Collections = _collections.TryGetValue(item.Key, out var factCollections)
                    ? factCollections.ToImmutableDictionary(StringComparer.Ordinal)
                    : ImmutableDictionary<string, ImmutableArray<string>>.Empty.WithComparers(StringComparer.Ordinal),
                SemanticCollections = _semanticCollections.TryGetValue(item.Key, out var typedCollections)
                    ? typedCollections.ToImmutableDictionary(StringComparer.Ordinal)
                    : ImmutableDictionary<string, SemanticCollection>.Empty.WithComparers(StringComparer.Ordinal),
                ValuePositions = valuePositions.TryGetValue(item.Key, out var factValuePositions)
                    ? factValuePositions.ToImmutableDictionary(StringComparer.Ordinal)
                    : ImmutableDictionary<string, int>.Empty.WithComparers(StringComparer.Ordinal),
                CollectionPositions = collectionPositions.TryGetValue(item.Key, out var factCollectionPositions)
                    ? factCollectionPositions.ToImmutableDictionary(StringComparer.Ordinal)
                    : ImmutableDictionary<string, ImmutableArray<int>>.Empty.WithComparers(StringComparer.Ordinal),
                CollectionSentenceEnds = collectionPositions.TryGetValue(item.Key, out var positionedCollections)
                    ? positionedCollections.ToImmutableDictionary(
                        entry => entry.Key,
                        entry => entry.Value
                            .Select(position => SequenceInputTokenMatcher.FindSentenceEnd(input, tokens, position))
                            .ToImmutableArray(),
                        StringComparer.Ordinal)
                    : ImmutableDictionary<string, ImmutableArray<int>>.Empty.WithComparers(StringComparer.Ordinal)
            })
            .ToImmutableArray();
    }
}
