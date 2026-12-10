using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticFactValueReader;

namespace Lattice.Core.Generation;

internal sealed record RequirementBlock(int Position, int End, ProgramRequirement Header);

/// <summary>
/// Collects the loop and conditional blocks a request declares and nests their bodies innermost
/// first, turning flat requirement events into scoped program structure.
/// </summary>
internal static class RequirementBlockAssembler
{
    private const string WhileFactId = "program.requirement.while";
    private const string ConditionValueId = "condition";

    internal static bool TryCollectLoopBlocks(
        ImmutableArray<SequenceSemanticFact> facts,
        List<RequirementBlock> blocks,
        out string? error)
    {
        error = null;
        var loops = new List<RequirementBlock>();
        var whileFact = facts.FirstOrDefault(fact => fact.Id == WhileFactId);
        if (whileFact is not null)
        {
            if (!TryGetExpressions(whileFact, ConditionValueId, out var conditions) || conditions.IsDefaultOrEmpty)
            {
                error = "A while request needs typed conditions.";
                return false;
            }

            var positions = GetCollectionPositions(whileFact, ConditionValueId, conditions.Length);
            for (var index = 0; index < conditions.Length; index++)
            {
                loops.Add(new RequirementBlock(positions[index], int.MaxValue, new WhileRequirement(conditions[index], [])));
            }
        }

        var iterationFact = facts.FirstOrDefault(fact => fact.Id == "program.requirement.iteration");
        if (iterationFact is not null)
        {
            if (!TryGetCollection(iterationFact, "item", out var items) || items.IsDefaultOrEmpty ||
                !TryGetExpressions(iterationFact, "source", out var sources) || sources.Length != items.Length)
            {
                error = "An iteration request needs aligned item names and typed sources.";
                return false;
            }

            var positions = GetCollectionPositions(iterationFact, "source", items.Length);
            for (var index = 0; index < items.Length; index++)
            {
                loops.Add(new RequirementBlock(positions[index], int.MaxValue, new IterationRequirement(items[index], sources[index], [])));
            }
        }

        loops = loops.OrderBy(block => block.Position).ToList();
        var ends = facts.FirstOrDefault(fact => fact.Id == "program.requirement.repetition-end");
        if (ends is not null && TryGetCollection(ends, "end", out var markers))
        {
            foreach (var position in GetCollectionPositions(ends, "end", markers.Length).Order())
            {
                var open = loops.FindLastIndex(block => block.Position < position && block.End == int.MaxValue);
                if (open < 0)
                {
                    error = "An end-repetition marker requires an open repetition.";
                    return false;
                }

                loops[open] = loops[open] with { End = position };
            }
        }

        if (loops.Count(block => block.End == int.MaxValue) > 1)
        {
            error = "Nested repetitions need explicit end-repetition boundaries.";
            return false;
        }

        blocks.AddRange(loops);
        return true;
    }

    /// <summary>Builds all scoped bodies innermost first, rejecting overlapping non-nested spans.</summary>
    internal static bool TryProjectRequestBlocks(
        List<RequirementBlock> blocks,
        int? separator,
        ImmutableArray<RequirementEvent>.Builder events,
        ref int eventOrder,
        out string? error)
    {
        error = null;
        if (blocks.Any(block => block.End <= block.Position) || blocks.Any(outer => blocks.Any(inner =>
                outer.Position < inner.Position && inner.Position < outer.End && outer.End < inner.End)))
        {
            error = "Request block boundaries must be non-empty and properly nested.";
            return false;
        }

        var separatorUsed = false;
        foreach (var block in blocks.OrderByDescending(block => block.Position))
        {
            var children = Ordered(events.Where(item => item.Position > block.Position && item.Position < block.End)).ToArray();
            var hasElse = block.Header is ConditionalRequirement && !separatorUsed &&
                separator is { } boundary && boundary > block.Position && boundary < block.End;
            var body = children.Where(item => !hasElse || item.Position < separator!.Value)
                .Select(item => item.Requirement).ToImmutableArray();
            var elseBody = children.Where(item => hasElse && item.Position > separator!.Value)
                .Select(item => item.Requirement).ToImmutableArray();
            if (body.IsDefaultOrEmpty || (hasElse && elseBody.IsDefaultOrEmpty))
            {
                error = "A request block requires a statement in each declared body.";
                return false;
            }

            foreach (var child in children)
            {
                events.Remove(child);
            }

            ProgramRequirement? requirement = block.Header switch
            {
                WhileRequirement repetition => repetition with { Body = body },
                IterationRequirement iteration => iteration with { Body = body },
                ConditionalRequirement conditional => conditional with { ThenRequirements = body, ElseRequirements = elseBody },
                _ => null
            };
            if (requirement is null)
            {
                error = "The request names an unsupported block header.";
                return false;
            }

            events.Add(new RequirementEvent(block.Position, eventOrder++, requirement));
            separatorUsed |= hasElse;
        }

        return true;
    }

    internal static IEnumerable<RequirementEvent> Ordered(IEnumerable<RequirementEvent> events) =>
        events
            .OrderBy(item => item.Position)
            .ThenBy(item => item.Order);
}
