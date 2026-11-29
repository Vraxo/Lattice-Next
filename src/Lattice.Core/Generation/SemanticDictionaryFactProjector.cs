using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticFactValueReader;

namespace Lattice.Core.Generation;

internal static class SemanticDictionaryFactProjector
{
    private const string MappingKindValueId = "kind";
    private const string MappingItemValueId = "item";
    private const string MappingParameterValueId = "parameter";
    private const string MappingResultValueId = "result";
    private const string MappingOffsetValueId = "offset";
    private const string MappingLengthKind = "length";
    private const string MappingSquareKind = "square";
    private const string MappingOffsetKind = "offset";

    private const string DictionaryIterationCollectionValueId = "collection";
    private const string DictionaryNameValueId = "name";
    private const string DictionaryKeysValueId = "keys";
    private const string DictionaryValuesValueId = "values";
    private const string DictionaryKeyNameValueId = "key";
    private const string DictionaryValueNameValueId = "value";

    /// <summary>
    /// Projects "given a dictionary, prints each key with its value" onto a mapping the program fills in later,
    /// followed by the loop that reports each pair. The three names are request data; the note that marks the
    /// mapping as still empty comes from the declared policy.
    /// </summary>
    internal static bool TryCreateDeclaredDictionaryIteration(
        SequenceSemanticFact iteration,
        GenerationExampleData? exampleData,
        out SemanticProgram? program,
        out string? error)
    {
        program = null;
        error = null;

        var keyName = ReadName(iteration, DictionaryKeyNameValueId);
        var valueName = ReadName(iteration, DictionaryValueNameValueId);
        var collectionName = ReadName(iteration, DictionaryIterationCollectionValueId);
        if (keyName is null || valueName is null || collectionName is null)
        {
            error = "A dictionary iteration requires the key, the value, and the collection names.";
            return false;
        }

        if (string.Equals(keyName, valueName, StringComparison.Ordinal))
        {
            error = "A dictionary iteration requires two different names.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(exampleData?.EmptyMappingNote))
        {
            error = "A dictionary iteration requires the declared note that marks the mapping as empty.";
            return false;
        }

        var iterationProgram = new SemanticProgram(
        [
            new AssignmentRequirement(
                collectionName,
                new SemanticPlaceholderMappingExpression(exampleData.EmptyMappingNote)),
            new DictionaryIterationRequirement(
                keyName,
                valueName,
                new SemanticNameExpression(collectionName),
                [
                    new OutputRequirement(new SemanticArgumentsExpression(
                    [
                        new SemanticNameExpression(keyName),
                        new SemanticNameExpression(valueName)
                    ]))
                ])
        ]);

        if (!SemanticProgramValidator.IsValid(iterationProgram))
        {
            error = "The projected dictionary iteration requirements are not structurally valid.";
            return false;
        }

        program = iterationProgram;
        return true;
    }

    /// <summary>
    /// Whether a mapping fact carries every value its projection needs. A request that names only some of them
    /// is not a mapping request, so the other projections still get their turn instead of a failed plan.
    /// </summary>
    internal static bool IsCompleteDictionaryMapping(SequenceSemanticFact mapping) =>
        mapping.Values.TryGetValue(MappingKindValueId, out var kind) && !string.IsNullOrWhiteSpace(kind) &&
        mapping.Values.TryGetValue(MappingItemValueId, out var item) && !string.IsNullOrWhiteSpace(item) &&
        mapping.Values.TryGetValue(MappingParameterValueId, out var parameter) &&
        !string.IsNullOrWhiteSpace(parameter);

    /// <summary>
    /// Projects "builds a dictionary that maps each number to the square of it" onto a function that returns a
    /// dictionary comprehension, followed by the demonstration call the policy supplies because the request
    /// states none. The item, the parameter, and any declared result name are request data.
    /// </summary>
    internal static bool TryCreateDictionaryMapping(
        SequenceSemanticFact mapping,
        GenerationExampleData? exampleData,
        out SemanticProgram? program,
        out string? error)
    {
        program = null;
        error = null;

        if (exampleData is null || exampleData.SampleCall is null)
        {
            error = "A dictionary mapping requires the declared sample-call policy.";
            return false;
        }

        if (!mapping.Values.TryGetValue(MappingKindValueId, out var kind) ||
            !mapping.Values.TryGetValue(MappingItemValueId, out var declaredItem) ||
            !mapping.Values.TryGetValue(MappingParameterValueId, out var declaredParameter) ||
            string.IsNullOrWhiteSpace(declaredItem) ||
            string.IsNullOrWhiteSpace(declaredParameter))
        {
            error = "A dictionary mapping requires the item and the parameter it maps.";
            return false;
        }

        var item = declaredItem.Trim().Trim(LiteralEntryTrimCharacters);
        var parameter = declaredParameter.Trim().Trim(LiteralEntryTrimCharacters);
        if (item.Length == 0 || parameter.Length == 0)
        {
            error = "A dictionary mapping requires the item and the parameter it maps.";
            return false;
        }

        var result = mapping.Values.TryGetValue(MappingResultValueId, out var declaredResult) &&
            !string.IsNullOrWhiteSpace(declaredResult)
            ? declaredResult.Trim().Trim(LiteralEntryTrimCharacters)
            : exampleData.SampleCall.ResultName;
        if (result.Length == 0)
        {
            error = "A dictionary mapping requires the name of the dictionary it builds.";
            return false;
        }

        var itemName = new SemanticNameExpression(item);
        SemanticExpression value;
        ImmutableArray<string> samples;
        switch (kind?.Trim())
        {
            case MappingLengthKind:
                value = new SemanticLengthExpression(itemName);
                samples = exampleData.SampleCall.Texts;
                break;
            case MappingSquareKind:
                value = new SemanticBinaryExpression(
                    SemanticExpressionOperator.Multiply,
                    itemName,
                    new SemanticNameExpression(item));
                samples = exampleData.SampleCall.Numbers;
                break;
            case MappingOffsetKind:
                if (!mapping.Values.TryGetValue(MappingOffsetValueId, out var declaredOffset) ||
                    !decimal.TryParse(declaredOffset?.Trim(), System.Globalization.NumberStyles.Number,
                        System.Globalization.CultureInfo.InvariantCulture, out _))
                {
                    error = "A dictionary mapping by offset requires the offset it adds.";
                    return false;
                }

                value = new SemanticBinaryExpression(
                    SemanticExpressionOperator.Add,
                    itemName,
                    new SemanticNumberExpression(declaredOffset!.Trim()));
                samples = exampleData.SampleCall.Numbers;
                break;
            default:
                error = "A dictionary mapping requires the value it maps each item to.";
                return false;
        }

        var sampleItems = ImmutableArray.CreateBuilder<SemanticExpression>(samples.Length);
        foreach (var sample in samples)
        {
            sampleItems.Add(kind?.Trim() == MappingLengthKind
                ? new SemanticTextExpression(sample)
                : new SemanticNumberExpression(sample));
        }

        var mappingProgram = new SemanticProgram(
        [
            new FunctionRequirement(
                exampleData.SampleCall.FunctionName,
                [new FunctionParameter(parameter, null)],
                null,
                [
                    new DictionaryMapRequirement(
                        result,
                        item,
                        new SemanticNameExpression(parameter),
                        value),
                    new ReturnRequirement(new SemanticNameExpression(result))
                ]),
            new OutputRequirement(new SemanticFunctionCallExpression(
                exampleData.SampleCall.FunctionName,
                [new SemanticListLiteralExpression(sampleItems.ToImmutable())]))
        ]);

        if (!SemanticProgramValidator.IsValid(mappingProgram))
        {
            error = "The projected dictionary mapping requirements are not structurally valid.";
            return false;
        }

        program = mappingProgram;
        return true;
    }

    /// <summary>
    /// Projects "stores {'apple': 1.5} in a dictionary named prices, then prints each product and its price"
    /// onto an assignment of a mapping literal and a key/value loop printing both names. The declared name,
    /// the keys, the values, and the two loop names are all request data.
    /// </summary>
    internal static bool TryCreateDictionaryIteration(
        SequenceSemanticFact literal,
        out SemanticProgram? program,
        out string? error)
    {
        program = null;
        error = null;

        if (!literal.Values.TryGetValue(DictionaryNameValueId, out var declaredName) ||
            string.IsNullOrWhiteSpace(declaredName))
        {
            error = "A declared dictionary requires a name.";
            return false;
        }

        var name = declaredName.Trim().Trim(LiteralEntryTrimCharacters);
        if (name.Length == 0)
        {
            error = "A declared dictionary requires a name.";
            return false;
        }

        if (!TryGetCollection(literal, DictionaryKeysValueId, out var keys) || keys.IsDefaultOrEmpty)
        {
            error = "A declared dictionary requires the entries the request states.";
            return false;
        }

        if (!TryGetCollection(literal, DictionaryValuesValueId, out var values) ||
            values.Length != keys.Length)
        {
            error = "A declared dictionary needs one value per key.";
            return false;
        }

        if (!literal.Values.TryGetValue(DictionaryKeyNameValueId, out var declaredKey) ||
            !literal.Values.TryGetValue(DictionaryValueNameValueId, out var declaredValue) ||
            string.IsNullOrWhiteSpace(declaredKey) ||
            string.IsNullOrWhiteSpace(declaredValue))
        {
            error = "A declared dictionary iteration requires the key and value names it reports.";
            return false;
        }

        var keyName = declaredKey.Trim().Trim(LiteralEntryTrimCharacters);
        var valueName = declaredValue.Trim().Trim(LiteralEntryTrimCharacters);
        if (keyName.Length == 0 || valueName.Length == 0 ||
            string.Equals(keyName, valueName, StringComparison.Ordinal))
        {
            error = "A declared dictionary iteration requires two different names.";
            return false;
        }

        var entries = ImmutableArray.CreateBuilder<SemanticRecordEntry>(keys.Length);
        for (var index = 0; index < keys.Length; index++)
        {
            var key = keys[index].Trim().Trim(LiteralEntryTrimCharacters);
            if (key.Length == 0)
            {
                error = "A declared dictionary requires a key for every entry.";
                return false;
            }

            entries.Add(new SemanticRecordEntry(key, DataExpression(values[index])));
        }

        var dictionary = new SemanticProgram(
        [
            new AssignmentRequirement(name, new SemanticMapLiteralExpression(entries.ToImmutable())),
            new DictionaryIterationRequirement(
                keyName,
                valueName,
                new SemanticNameExpression(name),
                [
                    new OutputRequirement(
                        new SemanticArgumentsExpression(
                        [
                            new SemanticNameExpression(keyName),
                            new SemanticNameExpression(valueName)
                        ]))
                ])
        ]);

        if (!SemanticProgramValidator.IsValid(dictionary))
        {
            error = "The projected dictionary iteration requirements are not structurally valid.";
            return false;
        }

        program = dictionary;
        return true;
    }

    /// <summary>Reads one captured cell as the value it spells: a number when it parses as one, else text.</summary>
    private static SemanticExpression DataExpression(string cell)
    {
        var value = cell.Trim().Trim(LiteralEntryTrimCharacters);
        if (value.Length > 1 && value.StartsWith('-') &&
            decimal.TryParse(value[1..], System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture, out _))
        {
            return new SemanticUnaryExpression(
                SemanticExpressionOperator.Negative,
                new SemanticNumberExpression(value[1..]));
        }

        return decimal.TryParse(value, System.Globalization.NumberStyles.Number,
            System.Globalization.CultureInfo.InvariantCulture, out _)
            ? new SemanticNumberExpression(value)
            : new SemanticTextExpression(value);
    }
}
