using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticFactValueReader;

namespace Lattice.Core.Generation;

internal static class SemanticLoopFactProjector
{
    private const string OutputFactId = "program.requirement.output";
    private const string OutputValueId = "value";
    private const string ParityValueId = "parity";
    private const string CollectionLoopFactId = "program.collection-loop";
    private const string LoopItemValueId = "item";
    private const string LoopCollectionValueId = "collection";
    private const string LoopStartValueId = "start";
    private const string LoopEndValueId = "end";
    private const string ParityDivisor = "2";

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
                [.. contents.Items.Select(ToLiteralExpression)]),
            ToLiteralExpression(new SemanticCollectionItem(itemKind, initialValue)),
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
                new SemanticListLiteralExpression([.. contents.Items.Select(ToLiteralExpression)]),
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
                new SemanticListLiteralExpression([.. contents.Items.Select(ToLiteralExpression)]),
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

    private static bool RequestsOutput(ImmutableArray<SequenceSemanticFact> facts) =>
        facts.Any(fact =>
            string.Equals(fact.Id, "program.output", StringComparison.Ordinal) ||
            fact.Id.StartsWith("value.output", StringComparison.Ordinal));

    private static bool CarriesTypedOutput(ImmutableArray<SequenceSemanticFact> facts) =>
        facts.Any(fact =>
            string.Equals(fact.Id, OutputFactId, StringComparison.Ordinal) &&
            (fact.Expressions.ContainsKey(OutputValueId) ||
             fact.ExpressionCollections.ContainsKey(OutputValueId)));

    private static SemanticExpression ToLiteralExpression(SemanticCollectionItem item)
    {
        if (item.Kind == SemanticCollectionItemKind.Text)
        {
            return new SemanticTextExpression(item.Value);
        }

        var value = item.Value.Trim();
        return value.StartsWith('-') && value.Length > 1
            ? new SemanticUnaryExpression(
                SemanticExpressionOperator.Negative,
                new SemanticNumberExpression(value[1..]))
            : new SemanticNumberExpression(value);
    }
}
