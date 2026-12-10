using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticFactValueReader;

namespace Lattice.Core.Generation;

/// <summary>
/// Projects accumulation requests onto initialize, iterate, update and report statements.
/// </summary>
internal static class SemanticAccumulationFactProjector
{
    private const string OutputFactId = "program.requirement.output";
    private const string OutputValueId = "value";
    private const string AccumulationFactId = "program.accumulation";
    private const string AccumulationNameValueId = "accumulator";
    private const string AccumulationInitialValueId = "initial";
    private const string AccumulationItemValueId = "item";
    private const string AccumulationCollectionValueId = "collection";
    /// <summary>
    /// Projects a request that adds every item of a collection into a named accumulator: "starts total at 0
    /// and adds each number in [1, 2, 3] to total". The request supplies the accumulator, its initial value,
    /// the item name, and the collection contents; the shape — initialize, iterate, update, report — is the
    /// requirement model's and the pack spells each statement.
    /// </summary>
    internal static bool TryProjectAccumulations(
        ImmutableArray<SequenceSemanticFact> facts,
        GenerationExampleData? exampleData,
        ImmutableArray<ProgramRequirement>.Builder declarations,
        out string? error)
    {
        error = null;
        var fact = facts.FirstOrDefault(candidate => candidate.Id == AccumulationFactId);
        if (fact is null)
        {
            return true;
        }

        if (!TryGetCollection(fact, AccumulationNameValueId, out var names) ||
            names.Length != 1 ||
            string.IsNullOrWhiteSpace(names[0]))
        {
            error = "An accumulation requires one accumulator name.";
            return false;
        }

        var accumulator = names[0];
        var itemKind = SemanticCollectionItemKind.Number;
        var item = string.Empty;
        SemanticCollection? contents = null;
        var initialValue = string.Empty;

        if (TryGetCollection(fact, AccumulationItemValueId, out var items) &&
            items.Length == 1 &&
            !string.IsNullOrWhiteSpace(items[0]))
        {
            item = items[0];
        }

        if (fact.SemanticCollections.TryGetValue(AccumulationCollectionValueId, out var captured) &&
            !captured.Items.IsDefaultOrEmpty)
        {
            contents = captured;
            itemKind = captured.Items[0].Kind;
        }

        if (TryGetCollection(fact, AccumulationInitialValueId, out var initialValues) &&
            initialValues.Length == 1 &&
            !string.IsNullOrWhiteSpace(initialValues[0]))
        {
            initialValue = initialValues[0];
        }

        // A request that names no data falls back to the declared example data of its language pack: the same
        // single policy every under-specified request uses, never a task-shaped value.
        if (contents is null || item.Length == 0 || initialValue.Length == 0)
        {
            if (exampleData is null)
            {
                error = "An accumulation with unnamed data requires declared example data.";
                return false;
            }

            contents ??= new SemanticCollection(
                [.. exampleData.Numbers.Select(value =>
                    new SemanticCollectionItem(SemanticCollectionItemKind.Number, value))]);
            itemKind = contents.Items[0].Kind;
            item = item.Length == 0 ? exampleData.NumberItemName : item;
            initialValue = initialValue.Length == 0 ? exampleData.AccumulatorInitialValue : initialValue;
        }

        if (contents is null || contents.Items.IsDefaultOrEmpty || item.Length == 0 || initialValue.Length == 0)
        {
            error = "An accumulation requires one accumulator name, initial value, item name, and collection.";
            return false;
        }
        declarations.Add(new AccumulationRequirement(
            accumulator,
            itemKind,
            item,
            new SemanticListLiteralExpression(
                [.. contents.Items.Select(SemanticLoopLiteralFactory.ToLiteralExpression)]),
            SemanticLoopLiteralFactory.ToLiteralExpression(new SemanticCollectionItem(itemKind, initialValue)),
            new SemanticBinaryExpression(
                SemanticExpressionOperator.Add,
                new SemanticNameExpression(accumulator),
                new SemanticNameExpression(item))));

        // A request that asks to display the total reports the accumulator itself, unless it already stated
        // the output as a typed value expression.
        if (RequestsOutput(facts) && !CarriesTypedOutput(facts))
        {
            declarations.Add(new OutputRequirement(new SemanticNameExpression(accumulator)));
        }

        return true;
    }
    private static bool RequestsOutput(ImmutableArray<SequenceSemanticFact> facts) =>
        facts.Any(fact =>
            string.Equals(fact.Id, "program.output", StringComparison.Ordinal) ||
            fact.Id.StartsWith("value.output", StringComparison.Ordinal));

    private static bool CarriesTypedOutput(ImmutableArray<SequenceSemanticFact> facts) =>
        facts.Any(fact =>
            string.Equals(fact.Id, OutputFactId, StringComparison.Ordinal) &&
            (fact.Expressions.ContainsKey(OutputValueId) ||
             fact.ExpressionCollections.ContainsKey(OutputValueId)));
}
