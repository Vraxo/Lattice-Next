using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticFactValueReader;

namespace Lattice.Core.Generation;

/// <summary>
/// Projects a declared-collection iteration onto one loop program.
/// </summary>
internal static class SemanticCollectionLoopProjector
{
    private const string LoopItemValueId = "item";
    private const string LoopCollectionValueId = "collection";
    /// <summary>
    /// Projects "prints each number in the list [...]" onto one iteration over the request's own elements,
    /// whose body reports each one. The item name and the elements stay request data, a request that names
    /// no list takes the declared example data, and the pack spells the header and the reported value.
    /// </summary>
    internal static bool TryCreateCollectionLoop(
        SequenceSemanticFact loop,
        GenerationExampleData? exampleData,
        out SemanticProgram? program,
        out string? error)
    {
        program = null;
        error = null;

        var itemName = ReadName(loop, LoopItemValueId) ?? string.Empty;
        SemanticCollection? contents = null;
        if (loop.SemanticCollections.TryGetValue(LoopCollectionValueId, out var captured) &&
            !captured.Items.IsDefault)
        {
            contents = captured;
        }

        if (exampleData is not null)
        {
            contents ??= new SemanticCollection(
                [.. exampleData.Numbers.Select(value =>
                    new SemanticCollectionItem(SemanticCollectionItemKind.Number, value))]);
            itemName = itemName.Length == 0 ? exampleData.NumberItemName : itemName;
        }

        if (contents is null || contents.Items.IsDefault || itemName.Length == 0)
        {
            error = "A collection loop requires one item name and the collection it walks.";
            return false;
        }

        var item = new SemanticNameExpression(itemName);
        program = new SemanticProgram(
        [
            new IterationRequirement(
                itemName,
                new SemanticListLiteralExpression([.. contents.Items.Select(SemanticLoopLiteralFactory.ToLiteralExpression)]),
                [new OutputRequirement(item)])
        ]);

        if (!SemanticProgramValidator.IsValid(program))
        {
            error = "The projected collection loop requirements are not structurally valid.";
            program = null;
            return false;
        }

        return true;
    }
}
