using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>Projects generic request facts into the language-neutral program requirement model.</summary>
public static class SemanticProgramFactMapper
{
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
            if (!SemanticParityFilterProjector.TryCreateParityFilter(parity, facts, exampleData, out var filterProgram, out error))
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
            candidate.Id == DictionaryMappingFactId && DictionaryMappingProjector.IsCompleteDictionaryMapping(candidate));
        if (mapping is not null)
        {
            if (!DictionaryMappingProjector.TryCreateDictionaryMapping(mapping, exampleData, out var mappingProgram, out error))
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
            if (!DictionaryLiteralIterationProjector.TryCreateDictionaryIteration(dictionaryLiteral, out var dictionaryProgram, out error))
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
            if (!DeclaredDictionaryIterationProjector.TryCreateDeclaredDictionaryIteration(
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
            if (!SemanticRangeLoopProjector.TryCreateRangeLoop(rangeLoop, out var rangeProgram, out error))
            {
                return false;
            }

            program = rangeProgram;
            return true;
        }

        var collectionLoop = facts.FirstOrDefault(candidate => candidate.Id == CollectionLoopFactId);
        if (collectionLoop is not null)
        {
            if (!SemanticCollectionLoopProjector.TryCreateCollectionLoop(collectionLoop, exampleData, out var loopProgram, out error))
            {
                return false;
            }

            program = loopProgram;
            return true;
        }

        return SemanticRequirementProgramProjector.TryCreate(facts, exampleData, out program, out error);
    }
}
