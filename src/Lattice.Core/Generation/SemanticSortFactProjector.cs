using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticFactValueReader;

namespace Lattice.Core.Generation;

internal static class SemanticSortFactProjector
{
    private const string MultiFieldSortKeysValueId = "keys";
    private const string MultiFieldSortKindValue = "fields";
    private const string RecordSortFunctionValueId = "function";
    private const string RecordSortRecordsValueId = "records";
    private const string RecordSortFieldValueId = "field";
    private const string RecordSortOrderValueId = "order";
    private const string RecordSortSensitivityValueId = "sensitivity";
    private const string RecordSortKindValueId = "kind";
    private const string RecordSortKindValue = "records";
    private const string RecordSortDescendingValue = "descending";
    private const string RecordSortCaseInsensitiveValue = "case-insensitive";
    private const string RecordSortLiteralMap = "map";

    /// <summary>
    /// Whether a fact describes a several-key sort rather than another family that mentions records.
    /// </summary>
    internal static bool IsCompleteMultiFieldSort(SequenceSemanticFact fact) =>
        fact.Values.TryGetValue(RecordSortKindValueId, out var kind) &&
        string.Equals(kind?.Trim(), MultiFieldSortKindValue, StringComparison.Ordinal);

    /// <summary>
    /// Projects "returns the records sorted by those fields" onto a function that orders its own parameter by one
    /// value per requested key, followed by the demonstration call the policy supplies. The names and the ordering
    /// are request data; the generator's item name and the sample records are policy.
    /// </summary>
    internal static bool TryCreateMultiFieldSort(
        SequenceSemanticFact sortFact,
        GenerationExampleData? exampleData,
        out SemanticProgram? program,
        out string? error)
    {
        program = null;
        error = null;

        if (exampleData?.SampleCall?.Sort?.MultiField is not { } sort)
        {
            error = "A several-key record sort requires the declared sample policy.";
            return false;
        }

        var functionName = ReadName(sortFact, RecordSortFunctionValueId) ?? sort.FunctionName;
        var recordsName = ReadName(sortFact, RecordSortRecordsValueId) ?? sort.RecordsName;
        var keysName = ReadName(sortFact, MultiFieldSortKeysValueId) ?? sort.KeysName;
        if (functionName is null || recordsName is null || keysName is null)
        {
            error = "A several-key record sort requires the names its function and parameters take.";
            return false;
        }

        var caseInsensitive = sortFact.Values.TryGetValue(RecordSortSensitivityValueId, out var sensitivity) &&
            string.Equals(sensitivity?.Trim(), RecordSortCaseInsensitiveValue, StringComparison.Ordinal);

        SemanticExpression key = new SemanticSubscriptExpression(
            new SemanticNameExpression(sort.ItemName),
            new SemanticNameExpression(sort.KeyItemName));
        if (caseInsensitive)
        {
            key = new SemanticCaseFoldExpression(key);
        }

        var generator = new SemanticGeneratorExpression(
            sort.KeyItemName,
            new SemanticNameExpression(keysName),
            key);

        var records = ImmutableArray.CreateBuilder<SemanticExpression>(sort.Records.Length);
        foreach (var record in sort.Records)
        {
            if (record.Length != sort.Fields.Length)
            {
                error = "A sample record must hold one value per declared field.";
                return false;
            }

            var entries = ImmutableArray.CreateBuilder<SemanticRecordEntry>(record.Length);
            for (var index = 0; index < record.Length; index++)
            {
                var field = sort.Fields[index];
                SemanticExpression value = field.IsText
                    ? new SemanticTextExpression(record[index])
                    : new SemanticNumberExpression(record[index].Trim());
                entries.Add(new SemanticRecordEntry(field.Name, value));
            }

            records.Add(string.Equals(sort.RecordsLiteral, RecordSortLiteralMap, StringComparison.Ordinal)
                ? new SemanticMapLiteralExpression(entries.ToImmutable())
                : new SemanticRecordLiteralExpression(entries.ToImmutable()));
        }

        var keys = ImmutableArray.CreateBuilder<SemanticExpression>(sort.SortKeys.Length);
        foreach (var sortKey in sort.SortKeys)
        {
            keys.Add(new SemanticTextExpression(sortKey));
        }

        var multiFieldProgram = new SemanticProgram(
        [
            new FunctionRequirement(
                functionName,
                [
                    new FunctionParameter(recordsName, null),
                    new FunctionParameter(keysName, null)
                ],
                null,
                [
                    new ReturnRequirement(new SemanticSortExpression(
                        new SemanticNameExpression(recordsName),
                        sort.ItemName,
                        new SemanticTupleExpression(generator),
                        Descending: false))
                ]),
            new OutputRequirement(new SemanticFunctionCallExpression(
                functionName,
                [
                    new SemanticListLiteralExpression(records.ToImmutable()),
                    new SemanticListLiteralExpression(keys.ToImmutable())
                ]))
        ]);

        if (!SemanticProgramValidator.IsValid(multiFieldProgram))
        {
            error = "The projected several-key sort requirements are not structurally valid.";
            return false;
        }

        program = multiFieldProgram;
        return true;
    }

    /// <summary>
    /// Whether a fact describes a record sort rather than another family that mentions records.
    /// </summary>
    internal static bool IsCompleteRecordSort(SequenceSemanticFact fact) =>
        fact.Values.TryGetValue(RecordSortKindValueId, out var kind) &&
        string.Equals(kind?.Trim(), RecordSortKindValue, StringComparison.Ordinal);

    /// <summary>
    /// Projects "returns the records sorted by that field" onto a function that orders its own parameter by one
    /// field, followed by the demonstration call the policy supplies because the request states no data. The
    /// function, the two parameter names, and the ordering are request data.
    /// </summary>
    internal static bool TryCreateRecordSort(
        SequenceSemanticFact sortFact,
        GenerationExampleData? exampleData,
        out SemanticProgram? program,
        out string? error)
    {
        program = null;
        error = null;

        if (exampleData?.SampleCall?.Sort is not { } sort)
        {
            error = "A record sort requires the declared sample sort policy.";
            return false;
        }

        var functionName = ReadName(sortFact, RecordSortFunctionValueId) ?? sort.FunctionName;
        var recordsName = ReadName(sortFact, RecordSortRecordsValueId) ?? sort.RecordsName;
        var fieldName = ReadName(sortFact, RecordSortFieldValueId) ?? sort.FieldName;
        if (functionName is null || recordsName is null || fieldName is null)
        {
            error = "A record sort requires the names its function and parameters take.";
            return false;
        }

        var descending = sortFact.Values.TryGetValue(RecordSortOrderValueId, out var order) &&
            string.Equals(order?.Trim(), RecordSortDescendingValue, StringComparison.Ordinal);
        var caseInsensitive = sortFact.Values.TryGetValue(RecordSortSensitivityValueId, out var sensitivity) &&
            string.Equals(sensitivity?.Trim(), RecordSortCaseInsensitiveValue, StringComparison.Ordinal);

        var sample = sort.Samples.FirstOrDefault(candidate => candidate.CaseInsensitive == caseInsensitive);
        if (sample is null)
        {
            error = "The declared sample sort policy has no demonstration for this ordering.";
            return false;
        }

        SemanticExpression key = new SemanticSubscriptExpression(
            new SemanticNameExpression(sort.ItemName),
            new SemanticNameExpression(fieldName));
        if (caseInsensitive)
        {
            key = new SemanticCaseFoldExpression(key);
        }

        var records = ImmutableArray.CreateBuilder<SemanticExpression>(sample.Records.Length);
        foreach (var record in sample.Records)
        {
            if (record.Length != sort.Fields.Length)
            {
                error = "A sample record must hold one value per declared field.";
                return false;
            }

            var entries = ImmutableArray.CreateBuilder<SemanticRecordEntry>(record.Length);
            for (var index = 0; index < record.Length; index++)
            {
                var field = sort.Fields[index];
                SemanticExpression value = field.IsText
                    ? new SemanticTextExpression(record[index])
                    : new SemanticNumberExpression(record[index].Trim());
                entries.Add(new SemanticRecordEntry(field.Name, value));
            }

            records.Add(string.Equals(sample.RecordsLiteral, RecordSortLiteralMap, StringComparison.Ordinal)
                ? new SemanticMapLiteralExpression(entries.ToImmutable())
                : new SemanticRecordLiteralExpression(entries.ToImmutable()));
        }

        var sortProgram = new SemanticProgram(
        [
            new FunctionRequirement(
                functionName,
                [
                    new FunctionParameter(recordsName, null),
                    new FunctionParameter(fieldName, null)
                ],
                null,
                [
                    new ReturnRequirement(new SemanticSortExpression(
                        new SemanticNameExpression(recordsName),
                        sort.ItemName,
                        key,
                        descending))
                ]),
            new OutputRequirement(new SemanticFunctionCallExpression(
                functionName,
                [
                    new SemanticListLiteralExpression(records.ToImmutable()),
                    new SemanticTextExpression(sample.Field)
                ]))
        ]);

        if (!SemanticProgramValidator.IsValid(sortProgram))
        {
            error = "The projected record sort requirements are not structurally valid.";
            return false;
        }

        program = sortProgram;
        return true;
    }

}
