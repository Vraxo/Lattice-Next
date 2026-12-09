using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>Checks the sample call, sort, and example-data policy a pack declares.</summary>
internal static class LanguagePackSampleRules
{
    internal static bool IsValidSampleMultiFieldSort(GenerationSampleMultiFieldSort? sort) =>
        sort is null ||
        (LanguagePackIdentifierRules.IsIdentifier(sort.FunctionName) &&
         LanguagePackIdentifierRules.IsIdentifier(sort.RecordsName) &&
         LanguagePackIdentifierRules.IsIdentifier(sort.KeysName) &&
         LanguagePackIdentifierRules.IsIdentifier(sort.ItemName) &&
         LanguagePackIdentifierRules.IsIdentifier(sort.KeyItemName) &&
         !sort.Fields.IsDefaultOrEmpty &&
         sort.Fields.Length <= 16 &&
         sort.Fields.All(field => field is not null && LanguagePackIdentifierRules.IsIdentifier(field.Name)) &&
         !sort.SortKeys.IsDefaultOrEmpty &&
         sort.SortKeys.Length <= 16 &&
         sort.SortKeys.All(key => sort.Fields.Any(field => string.Equals(field.Name, key, StringComparison.Ordinal))) &&
         sort.RecordsLiteral is "record" or "map" &&
         !sort.Records.IsDefaultOrEmpty &&
         sort.Records.Length <= 32 &&
         sort.Records.All(record =>
             !record.IsDefault &&
             record.Length == sort.Fields.Length &&
             record.Zip(sort.Fields).All(pair =>
                 !string.IsNullOrWhiteSpace(pair.First) &&
                 (pair.Second.IsText ||
                  decimal.TryParse(pair.First, System.Globalization.NumberStyles.Number,
                      System.Globalization.CultureInfo.InvariantCulture, out _)))));

    internal static bool IsValidSampleSort(GenerationSampleSortPolicy sort) =>
        LanguagePackIdentifierRules.IsIdentifier(sort.FunctionName) &&
        LanguagePackIdentifierRules.IsIdentifier(sort.RecordsName) &&
        LanguagePackIdentifierRules.IsIdentifier(sort.FieldName) &&
        LanguagePackIdentifierRules.IsIdentifier(sort.ItemName) &&
        !sort.Fields.IsDefaultOrEmpty &&
        sort.Fields.Length <= 16 &&
        sort.Fields.All(field => field is not null && LanguagePackIdentifierRules.IsIdentifier(field.Name)) &&
        sort.Fields.Select(field => field.Name).Distinct(StringComparer.Ordinal).Count() == sort.Fields.Length &&
        !sort.Samples.IsDefaultOrEmpty &&
        sort.Samples.Length <= 8 &&
        sort.Samples.All(sample =>
            sample is not null &&
            sort.Fields.Any(field => string.Equals(field.Name, sample.Field, StringComparison.Ordinal)) &&
            sample.RecordsLiteral is "record" or "map" &&
            !sample.Records.IsDefaultOrEmpty &&
            sample.Records.Length <= 32 &&
            sample.Records.All(record =>
                !record.IsDefault &&
                record.Length == sort.Fields.Length &&
                record.Zip(sort.Fields).All(pair =>
                    !string.IsNullOrWhiteSpace(pair.First) &&
                    (pair.Second.IsText ||
                     decimal.TryParse(pair.First, System.Globalization.NumberStyles.Number,
                         System.Globalization.CultureInfo.InvariantCulture, out _))))) &&
        IsValidSampleMultiFieldSort(sort.MultiField);

    internal static bool IsValidSampleCall(GenerationSampleCallPolicy policy) =>
        LanguagePackIdentifierRules.IsIdentifier(policy.FunctionName) &&
        LanguagePackIdentifierRules.IsIdentifier(policy.ResultName) &&
        !policy.Numbers.IsDefaultOrEmpty &&
        policy.Numbers.Length <= 32 &&
        policy.Numbers.All(value =>
            !string.IsNullOrWhiteSpace(value) &&
            decimal.TryParse(value, System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture, out _)) &&
        !policy.Texts.IsDefaultOrEmpty &&
        policy.Texts.Length <= 32 &&
        policy.Texts.All(value => !string.IsNullOrWhiteSpace(value)) &&
        (policy.Sort is null || IsValidSampleSort(policy.Sort)) &&
        (policy.GroupedAggregation is null || IsValidSampleGroupedAggregation(policy.GroupedAggregation));

    internal static bool IsValidSampleGroupedAggregation(GenerationSampleGroupedAggregation aggregation) =>
        LanguagePackIdentifierRules.IsIdentifier(aggregation.RecordsName) &&
        LanguagePackIdentifierRules.IsIdentifier(aggregation.TotalsName) &&
        LanguagePackIdentifierRules.IsIdentifier(aggregation.KeyName) &&
        LanguagePackIdentifierRules.IsIdentifier(aggregation.TotalName) &&
        !aggregation.Groups.IsDefaultOrEmpty &&
        aggregation.Groups.Length <= 32 &&
        aggregation.Groups.All(group => !string.IsNullOrWhiteSpace(group)) &&
        !aggregation.Measures.IsDefaultOrEmpty &&
        aggregation.Measures.Length == aggregation.Groups.Length &&
        aggregation.Measures.All(measure =>
            !string.IsNullOrWhiteSpace(measure) &&
            decimal.TryParse(measure, System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture, out _));

    internal static bool IsValidExampleData(GenerationExampleData data) =>
        !data.Numbers.IsDefaultOrEmpty &&
        data.Numbers.Length <= 64 &&
        data.Numbers.All(value =>
            !string.IsNullOrWhiteSpace(value) &&
            value.Length <= 64 &&
            decimal.TryParse(value, System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture, out _)) &&
        LanguagePackIdentifierRules.IsIdentifier(data.NumberItemName) &&
        !string.IsNullOrWhiteSpace(data.AccumulatorInitialValue) &&
        decimal.TryParse(data.AccumulatorInitialValue, System.Globalization.NumberStyles.Number,
            System.Globalization.CultureInfo.InvariantCulture, out _) &&
        (data.NumberVariableValues.IsDefaultOrEmpty
            ? data.Ordinals.IsDefaultOrEmpty
            : data.NumberVariableValues.Length <= 32 &&
              data.NumberVariableValues.All(value =>
                  !string.IsNullOrWhiteSpace(value) &&
                  decimal.TryParse(value, System.Globalization.NumberStyles.Number,
                      System.Globalization.CultureInfo.InvariantCulture, out _)) &&
              data.Ordinals.Length == data.NumberVariableValues.Length &&
              data.Ordinals.All(LanguagePackIdentifierRules.IsIdentifier)) &&
        (string.IsNullOrEmpty(data.EmptyMappingNote) || data.EmptyMappingNote.Length <= 128) &&
        (data.SampleCall is null || IsValidSampleCall(data.SampleCall)) &&
        (string.IsNullOrEmpty(data.IntegerValue) ||
            decimal.TryParse(data.IntegerValue, System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture, out _));
}
