using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticFactValueReader;

namespace Lattice.Core.Generation;

internal static class SemanticCollectionFactProjector
{
    private const string CollectionFilterSignatureFactId = "program.collection-filter.signature";
    private const string CollectionFilterComparisonFactId = "program.collection-filter.comparison";
    private const string CollectionFilterThresholdFactId = "program.collection-filter.threshold";
    private const string CollectionFilterAverageFactId = "program.collection-filter.average";
    private const string CollectionFilterNameValueId = "name";
    private const string CollectionFilterParameterValueId = "parameter";
    private const string CollectionFilterItemValueId = "item";
    private const string CollectionFilterOperatorValueId = "operator";
    private const string CollectionFilterThresholdValueId = "expression";
    private const string GroupedAggregationIntentFactId = "program.record-aggregation.intent";
    private const string GroupedAggregationRecordValueId = "record";
    private const string GroupedAggregationGroupValueId = "group";
    private const string GroupedAggregationMeasureValueId = "measure";

    /// <summary>
    /// Projects "returns a new list containing only the values that satisfy …" onto a function that returns the
    /// filtered collection, followed by the demonstration call the sample policy supplies. The function name,
    /// the parameter, the item, and the comparison are request data; only the numbers reported when the request
    /// states no collection come from the policy.
    /// </summary>
    internal static bool TryCreateCollectionFilter(
        ImmutableArray<SequenceSemanticFact> facts,
        GenerationExampleData? exampleData,
        out SemanticProgram? program,
        out string? error)
    {
        program = null;
        error = null;

        var signature = facts.FirstOrDefault(candidate => candidate.Id == CollectionFilterSignatureFactId);
        var comparison = facts.FirstOrDefault(candidate => candidate.Id == CollectionFilterComparisonFactId);
        if (signature is null || comparison is null)
        {
            error = "A collection filter requires the names and the comparison its function uses.";
            return false;
        }

        var functionName = ReadName(signature, CollectionFilterNameValueId);
        var parameterName = ReadName(signature, CollectionFilterParameterValueId);
        var itemName = ReadName(signature, CollectionFilterItemValueId);
        if (functionName is null || parameterName is null || itemName is null)
        {
            error = "A collection filter requires the function, the parameter, and the item names.";
            return false;
        }

        if (!comparison.ComparisonOperators.TryGetValue(CollectionFilterOperatorValueId, out var comparisonOperator))
        {
            error = "A collection filter requires the comparison its predicate makes.";
            return false;
        }

        var isAverage = facts.Any(fact => fact.Id == CollectionFilterAverageFactId);
        SemanticExpression right;
        if (isAverage)
        {
            right = new SemanticBinaryExpression(
                SemanticExpressionOperator.Divide,
                new SemanticTotalExpression(new SemanticNameExpression(parameterName)),
                new SemanticLengthExpression(new SemanticNameExpression(parameterName)));
        }
        else
        {
            var threshold = facts.FirstOrDefault(candidate => candidate.Id == CollectionFilterThresholdFactId);
            if (threshold is null ||
                !threshold.Expressions.TryGetValue(CollectionFilterThresholdValueId, out var thresholdValue))
            {
                error = "A collection filter requires the value it compares against.";
                return false;
            }

            right = thresholdValue;
        }

        if (exampleData is null ||
            exampleData.SampleCall is null ||
            exampleData.Numbers.IsDefaultOrEmpty)
        {
            error = "A collection filter requires the declared sample data.";
            return false;
        }

        var sampleNumbers = exampleData.Numbers;

        var sample = ImmutableArray.CreateBuilder<SemanticExpression>(sampleNumbers.Length);
        foreach (var number in sampleNumbers)
        {
            var value = new SemanticNumberExpression(number.Trim());
            if (!SemanticExpressionAnalysis.IsValid(value))
            {
                error = "A collection filter requires numeric sample values.";
                return false;
            }

            sample.Add(value);
        }

        var filteredProgram = new SemanticProgram(
        [
            new FunctionRequirement(
                functionName,
                [new FunctionParameter(parameterName, null)],
                null,
                [
                    new ReturnRequirement(new SemanticFilterExpression(
                        itemName,
                        new SemanticNameExpression(parameterName),
                        new SemanticBinaryExpression(
                            comparisonOperator,
                            new SemanticNameExpression(itemName),
                            right)))
                ]),
            new OutputRequirement(new SemanticFunctionCallExpression(
                functionName,
                [new SemanticListLiteralExpression(sample.ToImmutable())]))
        ]);

        if (!SemanticProgramValidator.IsValid(filteredProgram))
        {
            error = "The projected collection filter requirements are not structurally valid.";
            return false;
        }

        program = filteredProgram;
        return true;
    }

    /// <summary>
    /// Projects "groups the records by one field and totals another" onto the declared sample data: the records
    /// the request names are the loop's item, the two field names are its keys, and the totals dictionary, the
    /// current key, and the reported pair come from the policy. Nothing here names a group-and-sum algorithm;
    /// the plan is a data assignment, an empty mapping, one loop that raises each element, and one loop that
    /// reports the pairs.
    /// </summary>
    internal static bool TryCreateGroupedAggregation(
        SequenceSemanticFact aggregation,
        ImmutableArray<SequenceSemanticFact> facts,
        GenerationExampleData? exampleData,
        out SemanticProgram? program,
        out string? error)
    {
        program = null;
        error = null;

        if (exampleData?.SampleCall?.GroupedAggregation is not { } grouped)
        {
            error = "A grouped record total requires the declared sample policy.";
            return false;
        }

        if (!facts.Any(fact => fact.Id == GroupedAggregationIntentFactId))
        {
            error = "A grouped record total requires the request's intent.";
            return false;
        }

        if (!grouped.Groups.IsDefaultOrEmpty &&
            grouped.Groups.Length != grouped.Measures.Length)
        {
            error = "Every sample record of a grouped total needs one amount.";
            return false;
        }

        var itemName = ReadName(aggregation, GroupedAggregationRecordValueId);
        var groupName = ReadName(aggregation, GroupedAggregationGroupValueId);
        var measureName = ReadName(aggregation, GroupedAggregationMeasureValueId);
        if (itemName is null || groupName is null || measureName is null)
        {
            error = "A grouped record total requires the item, the group, and the measure names.";
            return false;
        }

        var recordItemName = itemName;
        var groupFieldName = groupName;
        var measureFieldName = measureName;
        var initialValue = exampleData.AccumulatorInitialValue;
        if (!SemanticExpressionAnalysis.IsValid(new SemanticNumberExpression(initialValue)))
        {
            error = "A grouped record total requires a numeric starting value.";
            return false;
        }

        var records = ImmutableArray.CreateBuilder<SemanticExpression>(grouped.Groups.Length);
        for (var index = 0; index < grouped.Groups.Length; index++)
        {
            records.Add(new SemanticRecordLiteralExpression(
            [
                new SemanticRecordEntry(groupName, new SemanticTextExpression(grouped.Groups[index])),
                new SemanticRecordEntry(measureName, new SemanticNumberExpression(grouped.Measures[index].Trim()))
            ]));
        }

        SemanticExpression GroupElement() =>
            new SemanticSubscriptExpression(
                new SemanticNameExpression(recordItemName),
                new SemanticTextExpression(groupFieldName));

        SemanticExpression MeasureElement() =>
            new SemanticSubscriptExpression(
                new SemanticNameExpression(recordItemName),
                new SemanticTextExpression(measureFieldName));

        var groupedProgram = new SemanticProgram(
        [
            new AssignmentRequirement(
                grouped.RecordsName,
                new SemanticListLiteralExpression(records.ToImmutable())),
            new AssignmentRequirement(
                grouped.TotalsName,
                new SemanticMapLiteralExpression(ImmutableArray<SemanticRecordEntry>.Empty)),
            new IterationRequirement(
                recordItemName,
                new SemanticNameExpression(grouped.RecordsName),
                [
                    new AssignmentRequirement(grouped.KeyName, GroupElement()),
                    new ElementAssignmentRequirement(
                        new SemanticSubscriptExpression(
                            new SemanticNameExpression(grouped.TotalsName),
                            new SemanticNameExpression(grouped.KeyName)),
                        new SemanticBinaryExpression(
                            SemanticExpressionOperator.Add,
                            new SemanticMethodCallExpression(
                                new SemanticNameExpression(grouped.TotalsName),
                                "get",
                                [
                                    new SemanticNameExpression(grouped.KeyName),
                                    new SemanticNumberExpression(initialValue)
                                ]),
                            MeasureElement()))
                ]),
            new DictionaryIterationRequirement(
                grouped.KeyName,
                grouped.TotalName,
                new SemanticNameExpression(grouped.TotalsName),
                [
                    new OutputRequirement(new SemanticArgumentsExpression(
                    [
                        new SemanticNameExpression(grouped.KeyName),
                        new SemanticNameExpression(grouped.TotalName)
                    ]))
                ])
        ]);

        if (!SemanticProgramValidator.IsValid(groupedProgram))
        {
            error = "The projected grouped record total requirements are not structurally valid.";
            return false;
        }

        program = groupedProgram;
        return true;
    }
}
