using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticFactValueReader;

namespace Lattice.Core.Generation;

/// <summary>
/// Projects a counted range iteration onto one loop program.
/// </summary>
internal static class SemanticRangeLoopProjector
{
    private const string LoopItemValueId = "item";
    private const string LoopStartValueId = "start";
    private const string LoopEndValueId = "end";
    /// <summary>
    /// Projects "prints each number from 1 to 5" onto one iteration over the numbers the request counts
    /// through, whose body reports each one. The item name and both bounds stay request data — the end is
    /// already the exclusive bound the request's words mean — and the pack spells how the range is written.
    /// </summary>
    internal static bool TryCreateRangeLoop(
        SequenceSemanticFact loop,
        out SemanticProgram? program,
        out string? error)
    {
        program = null;
        error = null;

        var itemName = ReadName(loop, LoopItemValueId);
        var start = ReadName(loop, LoopStartValueId);
        var exclusiveEnd = ReadName(loop, LoopEndValueId);
        if (itemName is null || start is null || exclusiveEnd is null)
        {
            error = "A counted loop requires one item name, a start value, and an exclusive end value.";
            return false;
        }

        var item = new SemanticNameExpression(itemName);
        program = new SemanticProgram(
        [
            new IterationRequirement(
                itemName,
                new SemanticRangeExpression(
                    new SemanticNumberExpression(start),
                    new SemanticNumberExpression(exclusiveEnd)),
                [new OutputRequirement(item)])
        ]);

        if (!SemanticProgramValidator.IsValid(program))
        {
            error = "The projected counted loop requirements are not structurally valid.";
            program = null;
            return false;
        }

        return true;
    }
}
