using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticFactValueReader;

namespace Lattice.Core.Generation;

/// <summary>
/// Projects parity-filtered iterations onto one guarded loop program.
/// </summary>
internal static class SemanticParityFilterProjector
{
    private const string ParityValueId = "parity";
    private const string CollectionLoopFactId = "program.collection-loop";
    private const string LoopItemValueId = "item";
    private const string LoopCollectionValueId = "collection";
    private const string ParityDivisor = "2";
    /// <summary>
    /// Projects "prints each number in [...] only if it is even" and its unnamed form onto one iteration whose
    /// body prints the item behind a parity guard. The guard is a remainder comparison against zero, which is
    /// what parity means; the collection, the item name, and the parity word stay request data, and a request
    /// that names no list takes the declared example data.
    /// </summary>
    internal static bool TryCreateParityFilter(
        SequenceSemanticFact parity,
        ImmutableArray<SequenceSemanticFact> facts,
        GenerationExampleData? exampleData,
        out SemanticProgram? program,
        out string? error)
    {
        program = null;
        error = null;

        if (!parity.Values.TryGetValue(ParityValueId, out var parityWord) ||
            !TryReadParityOperator(parityWord, out var comparison))
        {
            error = "A parity filter requires the parity it selects for.";
            return false;
        }

        var itemName = string.Empty;
        SemanticCollection? contents = null;
        if (parity.Values.TryGetValue(LoopItemValueId, out var capturedItem) &&
            !string.IsNullOrWhiteSpace(capturedItem))
        {
            itemName = capturedItem.Trim();
        }

        if (parity.SemanticCollections.TryGetValue(LoopCollectionValueId, out var capturedContents) &&
            !capturedContents.Items.IsDefaultOrEmpty)
        {
            contents = capturedContents;
        }

        var loop = facts.FirstOrDefault(candidate => candidate.Id == CollectionLoopFactId);
        if (loop is not null)
        {
            if (itemName.Length == 0 &&
                loop.Values.TryGetValue(LoopItemValueId, out var item) &&
                !string.IsNullOrWhiteSpace(item))
            {
                itemName = item.Trim();
            }

            if (contents is null &&
                loop.SemanticCollections.TryGetValue(LoopCollectionValueId, out var fromLoop) &&
                !fromLoop.Items.IsDefaultOrEmpty)
            {
                contents = fromLoop;
            }
        }

        if (exampleData is not null)
        {
            contents ??= new SemanticCollection(
                [.. exampleData.Numbers.Select(value =>
                    new SemanticCollectionItem(SemanticCollectionItemKind.Number, value))]);
            itemName = itemName.Length == 0 ? exampleData.NumberItemName : itemName;
        }

        if (contents is null || contents.Items.IsDefaultOrEmpty || itemName.Length == 0)
        {
            error = "A parity filter requires an item name and a collection.";
            return false;
        }

        var name = new SemanticNameExpression(itemName);
        var predicate = new SemanticBinaryExpression(
            comparison,
            new SemanticBinaryExpression(
                SemanticExpressionOperator.Remainder,
                name,
                new SemanticNumberExpression(ParityDivisor)),
            new SemanticNumberExpression("0"));

        var filter = new SemanticProgram(
        [
            new IterationRequirement(
                itemName,
                new SemanticListLiteralExpression([.. contents.Items.Select(SemanticLoopLiteralFactory.ToLiteralExpression)]),
                [
                    new ConditionalRequirement(
                        predicate,
                        [new OutputRequirement(name)],
                        ImmutableArray<ProgramRequirement>.Empty)
                ])
        ]);

        if (!SemanticProgramValidator.IsValid(filter))
        {
            error = "The projected parity filter requirements are not structurally valid.";
            return false;
        }

        program = filter;
        return true;
    }
    private static bool TryReadParityOperator(string parityWord, out SemanticExpressionOperator comparison)
    {
        comparison = SemanticExpressionOperator.Equal;
        switch (parityWord.Trim().ToLowerInvariant())
        {
            case "even":
                return true;
            case "odd":
                comparison = SemanticExpressionOperator.NotEqual;
                return true;
            default:
                return false;
        }
    }
}
