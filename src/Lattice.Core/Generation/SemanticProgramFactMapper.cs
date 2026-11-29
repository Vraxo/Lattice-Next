using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticFactValueReader;

namespace Lattice.Core.Generation;

/// <summary>Projects generic request facts into the language-neutral program requirement model.</summary>
public static class SemanticProgramFactMapper
{
    private sealed record RequirementBlock(int Position, int End, ProgramRequirement Header);

    private const string WhileFactId = "program.requirement.while";
    private const string ConditionFactId = "program.requirement.condition";
    private const string ConditionLayoutValueId = "layout";
    private const string TrailingConditionLayout = "trailing";
    private const string ConditionValueId = "condition";

    private const string CollectionFilterFactId = "program.collection-filter";
    private const string GroupedAggregationFactId = "program.record-aggregation";
    private const string MultiFieldSortFactId = "program.sort.fields";
    private const string RecordSortFactId = "program.sort.records";
    private const string DictionaryMappingFactId = "program.mapping.dictionary";
    private const string DictionaryIterationFactId = "program.dictionary-iteration";
    private const string DictionaryLiteralFactId = "program.declaration.dictionary";

    private const string ParityFilterFactId = "program.parity-filter";
    private const string CollectionLoopFactId = "program.collection-loop";
    private const string RangeLoopFactId = "program.range-loop";
    public static bool TryCreate(
        ImmutableArray<SequenceSemanticFact> facts,
        out SemanticProgram? program,
        out string? error) =>
        TryCreate(facts, exampleData: null, out program, out error);

    public static bool TryCreate(
        ImmutableArray<SequenceSemanticFact> facts,
        GenerationExampleData? exampleData,
        out SemanticProgram? program,
        out string? error)
    {
        program = null;
        error = null;
        if (facts.IsDefault)
        {
            error = "Semantic program facts must be initialized.";
            return false;
        }

        // A parity filter is a whole loop with a guarded body, so it is projected on its own: the request's
        // collection, item, and parity word, or the declared example data when the request names no list.
        var parity = facts.FirstOrDefault(candidate => candidate.Id == ParityFilterFactId);
        if (parity is not null)
        {
            if (!SemanticLoopFactProjector.TryCreateParityFilter(parity, facts, exampleData, out var filterProgram, out error))
            {
                return false;
            }

            program = filterProgram;
            return true;
        }

        // A collection filter is a whole function, so it is projected on its own.
        var collectionFilter = facts.FirstOrDefault(candidate => candidate.Id == CollectionFilterFactId);
        if (collectionFilter is not null)
        {
            if (!SemanticCollectionFactProjector.TryCreateCollectionFilter(facts, exampleData, out var filterExpressionProgram, out error))
            {
                return false;
            }

            program = filterExpressionProgram;
            return true;
        }

        // A several-key sort is a whole function, so it is projected on its own.
        var multiFieldSort = facts.FirstOrDefault(candidate =>
            candidate.Id == MultiFieldSortFactId && SemanticSortFactProjector.IsCompleteMultiFieldSort(candidate));
        if (multiFieldSort is not null)
        {
            if (!SemanticSortFactProjector.TryCreateMultiFieldSort(multiFieldSort, exampleData, out var multiFieldProgram, out error))
            {
                return false;
            }

            program = multiFieldProgram;
            return true;
        }

        // A record sort is a whole function, so it is projected on its own.
        var recordSort = facts.FirstOrDefault(candidate =>
            candidate.Id == RecordSortFactId && SemanticSortFactProjector.IsCompleteRecordSort(candidate));
        if (recordSort is not null)
        {
            if (!SemanticSortFactProjector.TryCreateRecordSort(recordSort, exampleData, out var sortProgram, out error))
            {
                return false;
            }

            program = sortProgram;
            return true;
        }

        // A dictionary mapping is a whole function, so it is projected on its own.
        var mapping = facts.FirstOrDefault(candidate =>
            candidate.Id == DictionaryMappingFactId && SemanticDictionaryFactProjector.IsCompleteDictionaryMapping(candidate));
        if (mapping is not null)
        {
            if (!SemanticDictionaryFactProjector.TryCreateDictionaryMapping(mapping, exampleData, out var mappingProgram, out error))
            {
                return false;
            }

            program = mappingProgram;
            return true;
        }

        // A declared dictionary is a whole data-carrying loop, so it is projected on its own.
        var dictionaryLiteral = facts.FirstOrDefault(candidate => candidate.Id == DictionaryLiteralFactId);
        if (dictionaryLiteral is not null)
        {
            if (!SemanticDictionaryFactProjector.TryCreateDictionaryIteration(dictionaryLiteral, out var dictionaryProgram, out error))
            {
                return false;
            }

            program = dictionaryProgram;
            return true;
        }

        // A grouped total is a whole data-carrying loop, so it is projected on its own.
        var aggregation = facts.FirstOrDefault(candidate => candidate.Id == GroupedAggregationFactId);
        if (aggregation is not null)
        {
            if (!SemanticCollectionFactProjector.TryCreateGroupedAggregation(aggregation, facts, exampleData, out var aggregationProgram, out error))
            {
                return false;
            }

            program = aggregationProgram;
            return true;
        }

        // A request that names only the keys and values of a dictionary it does not state is planned as a
        // mapping the reader fills in, followed by the loop that reports each pair.
        var dictionaryIteration = facts.FirstOrDefault(candidate => candidate.Id == DictionaryIterationFactId);
        if (dictionaryIteration is not null)
        {
            if (!SemanticDictionaryFactProjector.TryCreateDeclaredDictionaryIteration(
                    dictionaryIteration,
                    exampleData,
                    out var iterationProgram,
                    out error))
            {
                return false;
            }

            program = iterationProgram;
            return true;
        }

        // A declared loop is a whole program: it walks the numbers the request counts through or the elements
        // of the collection it names, and reports each one.
        var rangeLoop = facts.FirstOrDefault(candidate => candidate.Id == RangeLoopFactId);
        if (rangeLoop is not null)
        {
            if (!SemanticLoopFactProjector.TryCreateRangeLoop(rangeLoop, out var rangeProgram, out error))
            {
                return false;
            }

            program = rangeProgram;
            return true;
        }

        var collectionLoop = facts.FirstOrDefault(candidate => candidate.Id == CollectionLoopFactId);
        if (collectionLoop is not null)
        {
            if (!SemanticLoopFactProjector.TryCreateCollectionLoop(collectionLoop, exampleData, out var loopProgram, out error))
            {
                return false;
            }

            program = loopProgram;
            return true;
        }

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

        if (!SemanticFileFactProjector.TryProjectSerializationRoundTrips(facts, declarations, out error))
        {
            return false;
        }

        if (!SemanticFileFactProjector.TryProjectDirectoryListings(facts, declarations, out error))
        {
            return false;
        }

        if (!SemanticFileFactProjector.TryProjectFileLines(facts, declarations, out error))
        {
            return false;
        }

        if (!SemanticLoopFactProjector.TryProjectAccumulations(facts, exampleData, declarations, out error))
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

        if (!SemanticStatementFactProjector.TryProjectImportsAndApiCalls(facts, events, ref eventOrder, out error))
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

        if (!SemanticStatementFactProjector.TryProjectAssignments(facts, events, ref eventOrder, out error))
        {
            return false;
        }

        if (!SemanticStatementFactProjector.TryProjectOutputs(facts, events, ref eventOrder, out var branchSeparatorPosition, out error))
        {
            return false;
        }

        if (!SemanticStatementFactProjector.TryProjectCapturedOutput(facts, declarations, events, ref eventOrder))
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

        if (!TryCollectLoopBlocks(facts, blocks, out error) ||
            !TryProjectRequestBlocks(blocks, branchSeparatorPosition, events, ref eventOrder, out error))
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
            requirements.AddRange(Ordered(events).Select(item => item.Requirement));
        }
        else
        {
            requirements.AddRange(Ordered(events.Where(item => item.Position < conditionPosition))
                .Select(item => item.Requirement));
            var branchEvents = Ordered(events.Where(item => item.Position >= conditionPosition)).ToArray();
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

    private static bool TryCollectLoopBlocks(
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
    private static bool TryProjectRequestBlocks(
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

    private static IEnumerable<RequirementEvent> Ordered(IEnumerable<RequirementEvent> events) =>
        events
            .OrderBy(item => item.Position)
            .ThenBy(item => item.Order);

}
