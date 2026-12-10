using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticFactValueReader;

namespace Lattice.Core.Generation;

internal static class SemanticRequirementProgramProjector
{
    private const string ConditionFactId = "program.requirement.condition";
    private const string ConditionLayoutValueId = "layout";
    private const string TrailingConditionLayout = "trailing";
    private const string ConditionValueId = "condition";

    internal static bool TryCreate(
        ImmutableArray<SequenceSemanticFact> facts,
        GenerationExampleData? exampleData,
        out SemanticProgram? program,
        out string? error)
    {
        program = null;
        error = null;
        var events = ImmutableArray.CreateBuilder<RequirementEvent>();
        var eventOrder = 0;
        var declarations = ImmutableArray.CreateBuilder<ProgramRequirement>();
        if (!SemanticFunctionFactProjector.TryProjectFunctions(facts, declarations, events, ref eventOrder, out error))
        {
            return false;
        }

        if (!SemanticClassFactProjector.TryProjectClasses(facts, declarations, out error))
        {
            return false;
        }

        if (!SerializationRoundTripProjector.TryProjectSerializationRoundTrips(facts, declarations, out error))
        {
            return false;
        }

        if (!DirectoryListingProjector.TryProjectDirectoryListings(facts, declarations, out error))
        {
            return false;
        }

        if (!FileLinesProjector.TryProjectFileLines(facts, declarations, out error))
        {
            return false;
        }

        if (!SemanticAccumulationFactProjector.TryProjectAccumulations(facts, exampleData, declarations, out error))
        {
            return false;
        }

        if (!SemanticScalarFactProjector.TryProjectNumberDeclarations(facts, exampleData, declarations, out error))
        {
            return false;
        }

        if (!SemanticScalarFactProjector.TryProjectSignClassifications(facts, exampleData, declarations, out error))
        {
            return false;
        }

        if (!SemanticImportApiFactProjector.TryProjectImportsAndApiCalls(facts, events, ref eventOrder, out error))
        {
            return false;
        }

        var breaks = facts.FirstOrDefault(fact => fact.Id == "program.requirement.break");
        if (breaks is not null && TryGetCollection(breaks, "marker", out var breakMarkers))
        {
            foreach (var position in GetCollectionPositions(breaks, "marker", breakMarkers.Length))
            {
                events.Add(new RequirementEvent(position, eventOrder++, new BreakRequirement()));
            }
        }

        if (!SemanticAssignmentFactProjector.TryProjectAssignments(facts, events, ref eventOrder, out error))
        {
            return false;
        }

        if (!SemanticOutputFactProjector.TryProjectOutputs(facts, events, ref eventOrder, out var branchSeparatorPosition, out error))
        {
            return false;
        }

        if (!SemanticOutputFactProjector.TryProjectCapturedOutput(facts, declarations, events, ref eventOrder))
        {
            return false;
        }

        var blocks = new List<RequirementBlock>();
        SemanticExpression? condition = null;
        var conditionPosition = 0;
        var conditionFact = facts.FirstOrDefault(fact => fact.Id == ConditionFactId);
        if (conditionFact is not null)
        {
            if (!TryGetExpressions(conditionFact, ConditionValueId, out var conditions) || conditions.IsDefaultOrEmpty)
            {
                error = "A generic conditional requires typed condition expressions.";
                return false;
            }

            var trailing = conditionFact.Values.TryGetValue(ConditionLayoutValueId, out var layout) &&
                string.Equals(layout, TrailingConditionLayout, StringComparison.Ordinal);
            if (!trailing && conditionFact.CollectionSentenceEnds.TryGetValue(ConditionValueId, out var sentenceEnds))
            {
                if (sentenceEnds.IsDefault || sentenceEnds.Length != conditions.Length ||
                    !conditionFact.CollectionPositions.TryGetValue(ConditionValueId, out var positions) ||
                    positions.Length != conditions.Length)
                {
                    error = "Conditional request spans must align with their typed conditions.";
                    return false;
                }

                for (var index = 0; index < conditions.Length; index++)
                {
                    blocks.Add(new RequirementBlock(positions[index], sentenceEnds[index],
                        new ConditionalRequirement(conditions[index], [], [])));
                }
            }
            else
            {
                // Facts without request spans retain the existing scalar interpretation. A trailing
                // conditional deliberately owns the requirements preceding its condition.
                if (conditions.Length != 1)
                {
                    error = "A generic scalar conditional requires exactly one typed condition expression.";
                    return false;
                }

                condition = conditions[0];
                conditionPosition = trailing ? -1 : GetCollectionPositions(conditionFact, ConditionValueId, 1)[0];
            }
        }

        var requirements = ImmutableArray.CreateBuilder<ProgramRequirement>();
        foreach (var declaration in declarations)
        {
            requirements.Add(declaration);
        }

        if (!RequirementBlockAssembler.TryCollectLoopBlocks(facts, blocks, out error) ||
            !RequirementBlockAssembler.TryProjectRequestBlocks(blocks, branchSeparatorPosition, events, ref eventOrder, out error))
        {
            return false;
        }

        if (condition is not null && blocks.Any(block => block.Header is WhileRequirement or IterationRequirement))
        {
            error = "A loop cannot be combined with an unscoped scalar conditional.";
            return false;
        }

        if (condition is null)
        {
            requirements.AddRange(RequirementBlockAssembler.Ordered(events).Select(item => item.Requirement));
        }
        else
        {
            requirements.AddRange(RequirementBlockAssembler.Ordered(events.Where(item => item.Position < conditionPosition))
                .Select(item => item.Requirement));
            var branchEvents = RequirementBlockAssembler.Ordered(events.Where(item => item.Position >= conditionPosition)).ToArray();
            var separatorPosition = branchSeparatorPosition.GetValueOrDefault(-1);
            var hasSeparator = separatorPosition > conditionPosition;
            var thenRequirements = hasSeparator
                ? branchEvents.TakeWhile(item => item.Position < separatorPosition)
                    .Select(item => item.Requirement)
                    .ToImmutableArray()
                : branchEvents.Select(item => item.Requirement).ToImmutableArray();
            var elseRequirements = hasSeparator
                ? branchEvents.SkipWhile(item => item.Position < separatorPosition)
                    .Select(item => item.Requirement)
                    .ToImmutableArray()
                : ImmutableArray<ProgramRequirement>.Empty;

            if (thenRequirements.IsDefaultOrEmpty && elseRequirements.IsDefaultOrEmpty)
            {
                error = "A generic scalar conditional requires at least one branch requirement.";
                return false;
            }

            if (thenRequirements.IsDefaultOrEmpty)
            {
                error = "A generic scalar conditional requires a true-branch requirement before its false branch.";
                return false;
            }

            requirements.Add(new ConditionalRequirement(condition, thenRequirements, elseRequirements));
        }

        if (requirements.Count == 0)
        {
            error = "No supported generic scalar program requirements were found.";
            return false;
        }

        var projection = new SemanticProgram(requirements.ToImmutable());
        if (!SemanticRepetitionPolicyProjector.TryApplyRepetitionHook(facts, projection, out projection, out error) ||
            !SemanticRepetitionPolicyProjector.TryApplyRepetitionCancellation(facts, projection, out projection, out error))
        {
            return false;
        }

        if (!SemanticProgramValidator.IsValid(projection))
        {
            error = "The projected generic program requirements are not structurally valid.";
            return false;
        }

        program = projection;
        return true;
    }
}
