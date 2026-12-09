using System.Collections.Immutable;
using System.Globalization;

namespace Lattice.Core.Generation;

/// <summary>Spells names, literals, and literal-shaped values wherever no operator precedence applies.</summary>
internal static class LiteralExpressionRenderer
{
    internal static bool TryRender(
        SemanticExpression expression,
        GenerationLanguagePack languagePack,
        GenerationInputSyntax syntax,
        out string rendered,
        out int precedence)
    {
        rendered = string.Empty;
        precedence = RenderPrecedence.Primary;
        if (expression is SemanticNameExpression name)
        {
            if (!InputSyntaxLexicalReader.IsIdentifier(name.Name, syntax))
            {
                return false;
            }

            rendered = name.Name;
        }
        else if (expression is SemanticNumberExpression number)
        {
            if (!InputSyntaxNumberSyntax.TryFormatNumberLiteral(
                number.Value, syntax.NumberLiteralFormat, out rendered))
            {
                return false;
            }
        }
        else if (expression is SemanticTextExpression text)
        {
            rendered = SequenceGenerationPipeline.EncodeStringLiteral(
                text.Value, languagePack.StringLiteralFormat);
        }
        else if (expression is SemanticBooleanExpression boolean)
        {
            if (syntax.BooleanLiteralFormat is not { } booleanFormat)
            {
                return false;
            }

            rendered = boolean.Value ? booleanFormat.TrueLiteral : booleanFormat.FalseLiteral;
        }
        else if (expression is SemanticProgramArgumentExpression programArgument)
        {
            if (syntax.ProgramArgumentFormat is not { } programArgumentFormat ||
                !programArgumentFormat.Format.Contains("{0}", StringComparison.Ordinal))
            {
                return false;
            }

            rendered = programArgumentFormat.Format.Replace(
                "{0}",
                programArgument.Position.ToString(CultureInfo.InvariantCulture),
                StringComparison.Ordinal);
        }
        else if (expression is SemanticListLiteralExpression list)
        {
            if (languagePack.CollectionLiteralFormat is not { } collectionLiteral ||
                !LiteralItemJoiner.TryJoin(
                    list.Items,
                    collectionLiteral.ItemSeparator,
                    (SemanticExpression item, out string itemRendered) =>
                        RenderChild(item, languagePack, syntax, parentPrecedence: 0, isRightOperand: false, out itemRendered),
                    out var renderedItems))
            {
                return false;
            }

            rendered = collectionLiteral.OpeningDelimiter +
                renderedItems +
                collectionLiteral.ClosingDelimiter;
        }
        else if (expression is SemanticRecordLiteralExpression record)
        {
            if (languagePack.RecordLiteralFormat is not { } recordLiteral ||
                !recordLiteral.EntryFormat.Contains("{0}", StringComparison.Ordinal) ||
                !recordLiteral.EntryFormat.Contains("{1}", StringComparison.Ordinal))
            {
                return false;
            }

            var entries = ImmutableArray.CreateBuilder<string>();
            foreach (var entry in record.Entries)
            {
                if (!LiteralValueRenderer.TryRenderValue(
                    entry.Value,
                    recordLiteral,
                    languagePack,
                    syntax,
                    out var renderedValue))
                {
                    return false;
                }

                entries.Add(recordLiteral.EntryFormat
                    .Replace("{0}", entry.Name, StringComparison.Ordinal)
                    .Replace("{1}", renderedValue, StringComparison.Ordinal));
            }

            rendered = recordLiteral.OpeningDelimiter +
                string.Join(recordLiteral.EntrySeparator, entries) +
                recordLiteral.ClosingDelimiter;
        }
        else if (expression is SemanticMapLiteralExpression map)
        {
            if (languagePack.MapLiteralFormat is not { } mapLiteral ||
                !mapLiteral.EntryFormat.Contains("{0}", StringComparison.Ordinal) ||
                !mapLiteral.EntryFormat.Contains("{1}", StringComparison.Ordinal))
            {
                return false;
            }

            var mapEntries = ImmutableArray.CreateBuilder<string>();
            foreach (var entry in map.Entries)
            {
                if (!LiteralValueRenderer.TryRenderValue(
                    entry.Value,
                    mapLiteral,
                    languagePack,
                    syntax,
                    out var renderedMapValue))
                {
                    return false;
                }

                mapEntries.Add(mapLiteral.EntryFormat
                    .Replace("{0}", entry.Name, StringComparison.Ordinal)
                    .Replace("{1}", renderedMapValue, StringComparison.Ordinal));
            }

            rendered = mapLiteral.OpeningDelimiter +
                string.Join(mapLiteral.EntrySeparator, mapEntries) +
                mapLiteral.ClosingDelimiter;
        }
        else if (expression is SemanticTupleExpression tuple)
        {
            if (languagePack.TupleFormat is not { } tupleFormat ||
                !tupleFormat.Contains("{0}", StringComparison.Ordinal) ||
                !RenderChild(tuple.Value, languagePack, syntax, parentPrecedence: 0, isRightOperand: false, out var renderedTupleValue))
            {
                return false;
            }

            rendered = tupleFormat.Replace("{0}", renderedTupleValue, StringComparison.Ordinal);
        }
        else
        {
            rendered = string.Empty;
            precedence = RenderPrecedence.Primary;
            return false;
        }

        return RenderedLengthGuard.WithinLimit(rendered);
    }

    /// <summary>Renders one child expression with the caller's pack and syntax, at the requested precedence.</summary>
    private static bool RenderChild(
        SemanticExpression expression,
        GenerationLanguagePack languagePack,
        GenerationInputSyntax syntax,
        int parentPrecedence,
        bool isRightOperand,
        out string rendered) =>
        SemanticExpressionRenderer.TryRenderChild(
            expression,
            languagePack,
            syntax,
            parentPrecedence,
            isRightOperand,
            out rendered);
}
