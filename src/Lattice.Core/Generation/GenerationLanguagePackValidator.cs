namespace Lattice.Core.Generation;

/// <summary>
/// Coordinates the checks that decide whether a language pack is internally consistent: the metadata gate here,
/// the grammar cross-references in <see cref="LanguagePackGrammarRules"/>, the format shapes in
/// <see cref="LanguagePackFormatRules"/>, the sample policy in <see cref="LanguagePackSampleRules"/>, and the
/// input syntax in <see cref="LanguagePackInputSyntaxRules"/>.
/// </summary>
internal static class GenerationLanguagePackValidator
{
    public static bool TryValidate(
        GenerationLanguagePack? pack,
        out string? error)
    {
        error = null;

        if (pack is null || pack.FormatVersion != 1)
        {
            error = "The generation language pack metadata is invalid.";
            return false;
        }

        if (pack.Productions.IsDefaultOrEmpty ||
            pack.Productions.Length > 128 ||
            pack.Bindings.IsDefaultOrEmpty ||
            pack.Bindings.Length > 32 ||
            pack.Operations.IsDefaultOrEmpty ||
            pack.Operations.Length > 128 ||
            pack.StringLiteralFormat is null ||
            string.IsNullOrEmpty(pack.StringLiteralFormat.OpeningDelimiter) ||
            string.IsNullOrEmpty(pack.StringLiteralFormat.ClosingDelimiter) ||
            pack.StringLiteralFormat.OpeningDelimiter.Length > 4 ||
            pack.StringLiteralFormat.ClosingDelimiter.Length > 4 ||
            pack.StringLiteralFormat.Escapes.IsDefault)
        {
            error = "The generation language pack metadata or collection sizes are invalid.";
            return false;
        }

        if (!LanguagePackIdentifierRules.IsIdentifier(pack.Language) ||
            !LanguagePackIdentifierRules.IsIdentifier(pack.StartSymbol) ||
            (pack.FileExtension is not null &&
                !LanguagePackIdentifierRules.IsFileExtension(pack.FileExtension)))
        {
            error = "The generation language pack names are invalid.";
            return false;
        }

        if (!TryValidateOptionalSections(pack, out error))
        {
            return false;
        }

        return LanguagePackGrammarRules.TryValidate(pack, out error);
    }

    private static bool TryValidateOptionalSections(GenerationLanguagePack pack, out string? error)
    {
        error = null;

        if ((pack.CollectionLiteralFormat is { } collectionFormat &&
                !LanguagePackInputSyntaxRules.IsValidCollectionLiteralFormat(collectionFormat)) ||
            (pack.RecordLiteralFormat is { } recordFormat &&
                !LanguagePackFormatRules.IsValidRecordLiteralFormat(recordFormat)) ||
            (pack.MapLiteralFormat is { } mapFormat &&
                !LanguagePackFormatRules.IsValidRecordLiteralFormat(mapFormat)) ||
            !LanguagePackFormatRules.IsValidExpressionFormat(pack.LengthFormat, 64, "{0}") ||
            !LanguagePackFormatRules.IsValidExpressionFormat(pack.TotalExpressionFormat, 64, "{0}") ||
            !LanguagePackFormatRules.IsValidExpressionFormat(pack.RangeExpressionFormat, 64, "{0}", "{1}") ||
            !LanguagePackFormatRules.IsValidExpressionFormat(pack.PlaceholderMappingFormat, 128, "{0}") ||
            !LanguagePackFormatRules.IsValidExpressionFormat(pack.FilterExpressionFormat, 128, "{0}", "{1}", "{2}", "{3}") ||
            !LanguagePackFormatRules.IsValidExpressionFormat(pack.SubscriptFormat, 64, "{0}", "{1}") ||
            !LanguagePackFormatRules.IsValidExpressionFormat(pack.CaseFoldFormat, 64, "{0}") ||
            !LanguagePackFormatRules.IsValidExpressionFormat(pack.SortedExpressionFormat, 128, "{0}", "{1}", "{2}") ||
            !LanguagePackFormatRules.IsValidExpressionFormat(pack.SortedExpressionReverseFormat, 128, "{0}", "{1}", "{2}") ||
            !LanguagePackFormatRules.IsValidExpressionFormat(pack.GeneratorExpressionFormat, 128, "{0}", "{1}", "{2}") ||
            !LanguagePackFormatRules.IsValidExpressionFormat(pack.TupleFormat, 64, "{0}") ||
            !LanguagePackFormatRules.IsValidApiExpressionFormats(pack.ApiExpressionFormats))
        {
            error = "The generation language pack expression formats are invalid.";
            return false;
        }

        if ((pack.InputSyntax is { } inputSyntax &&
                !LanguagePackInputSyntaxRules.IsValidInputSyntax(inputSyntax)) ||
            (pack.InterpolationFormat is { } interpolationFormat &&
                !LanguagePackFormatRules.IsValidInterpolationFormat(interpolationFormat)) ||
            (pack.ExampleData is { } exampleData &&
                !LanguagePackSampleRules.IsValidExampleData(exampleData)) ||
            (!pack.ConversionFormats.IsDefaultOrEmpty &&
                !LanguagePackFormatRules.IsValidConversionFormats(pack.ConversionFormats)))
        {
            error = "The generation language pack optional sections are invalid.";
            return false;
        }

        return true;
    }
}
