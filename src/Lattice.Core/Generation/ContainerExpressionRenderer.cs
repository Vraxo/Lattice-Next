namespace Lattice.Core.Generation;

/// <summary>
/// Spells the expressions that wrap another value: member access, lengths, ranges, filters, generators,
/// subscripts, case folds, and sorts.
/// </summary>
internal static class ContainerExpressionRenderer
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
        if (expression is SemanticMemberAccessExpression member)
        {
            if (!InputSyntaxLexicalReader.IsIdentifier(member.Member, syntax) ||
                syntax.MemberAccessFormat is not { } memberAccessFormat ||
                !RenderChild(
                    member.Target,
                    languagePack,
                    syntax,
                    RenderPrecedence.Primary,
                    isRightOperand: false,
                    out var memberTarget))
            {
                return false;
            }

            rendered = memberTarget + memberAccessFormat.Separator + member.Member;
        }
        else if (expression is SemanticLengthExpression length)
        {
            if (languagePack.LengthFormat is not { } lengthFormat ||
                !lengthFormat.Contains("{0}", StringComparison.Ordinal) ||
                !RenderChild(
                    length.Value,
                    languagePack,
                    syntax,
                    parentPrecedence: 0,
                    isRightOperand: false,
                    out var renderedLengthOperand))
            {
                return false;
            }

            rendered = lengthFormat.Replace("{0}", renderedLengthOperand, StringComparison.Ordinal);
        }
        else if (expression is SemanticRangeExpression range)
        {
            if (languagePack.RangeExpressionFormat is not { } rangeFormat ||
                !rangeFormat.Contains("{0}", StringComparison.Ordinal) ||
                !rangeFormat.Contains("{1}", StringComparison.Ordinal) ||
                !RenderChild(range.Start, languagePack, syntax, parentPrecedence: 0, isRightOperand: false, out var renderedRangeStart) ||
                !RenderChild(range.End, languagePack, syntax, parentPrecedence: 0, isRightOperand: false, out var renderedRangeEnd))
            {
                return false;
            }

            rendered = rangeFormat
                .Replace("{0}", renderedRangeStart, StringComparison.Ordinal)
                .Replace("{1}", renderedRangeEnd, StringComparison.Ordinal);
        }
        else if (expression is SemanticFilterExpression filter)
        {
            if (!RenderChild(filter.Source, languagePack, syntax, parentPrecedence: 0, isRightOperand: false, out var renderedSource) ||
                !RenderChild(filter.Predicate, languagePack, syntax, parentPrecedence: 0, isRightOperand: false, out var renderedPredicate) ||
                !FormatPlaceholderExpander.TryExpandFilter(
                    languagePack,
                    filter.ItemName,
                    renderedSource,
                    renderedPredicate,
                    out rendered))
            {
                return false;
            }
        }
        else if (expression is SemanticGeneratorExpression generator)
        {
            if (languagePack.GeneratorExpressionFormat is not { } generatorFormat ||
                !generatorFormat.Contains("{0}", StringComparison.Ordinal) ||
                !generatorFormat.Contains("{1}", StringComparison.Ordinal) ||
                !generatorFormat.Contains("{2}", StringComparison.Ordinal) ||
                !RenderChild(generator.Value, languagePack, syntax, parentPrecedence: 0, isRightOperand: false, out var renderedGeneratorValue) ||
                !RenderChild(generator.Source, languagePack, syntax, parentPrecedence: 0, isRightOperand: false, out var renderedGeneratorSource))
            {
                return false;
            }

            rendered = generatorFormat
                .Replace("{0}", renderedGeneratorValue, StringComparison.Ordinal)
                .Replace("{1}", generator.ItemName, StringComparison.Ordinal)
                .Replace("{2}", renderedGeneratorSource, StringComparison.Ordinal);
        }
        else if (expression is SemanticSubscriptExpression subscript)
        {
            if (languagePack.SubscriptFormat is not { } subscriptFormat ||
                !subscriptFormat.Contains("{0}", StringComparison.Ordinal) ||
                !subscriptFormat.Contains("{1}", StringComparison.Ordinal) ||
                !RenderChild(subscript.Target, languagePack, syntax, RenderPrecedence.Primary, false, out var renderedTarget) ||
                !RenderChild(subscript.Key, languagePack, syntax, parentPrecedence: 0, isRightOperand: false, out var renderedKey))
            {
                return false;
            }

            rendered = subscriptFormat
                .Replace("{0}", renderedTarget, StringComparison.Ordinal)
                .Replace("{1}", renderedKey, StringComparison.Ordinal);
        }
        else if (expression is SemanticCaseFoldExpression caseFold)
        {
            if (languagePack.CaseFoldFormat is not { } caseFoldFormat ||
                !caseFoldFormat.Contains("{0}", StringComparison.Ordinal) ||
                !RenderChild(caseFold.Value, languagePack, syntax, RenderPrecedence.Primary, false, out var renderedCaseFold))
            {
                return false;
            }

            rendered = caseFoldFormat.Replace("{0}", renderedCaseFold, StringComparison.Ordinal);
        }
        else if (expression is SemanticSortExpression sort)
        {
            var sortFormat = sort.Descending
                ? languagePack.SortedExpressionReverseFormat
                : languagePack.SortedExpressionFormat;
            if (sortFormat is not { } orderingFormat ||
                !orderingFormat.Contains("{0}", StringComparison.Ordinal) ||
                !orderingFormat.Contains("{1}", StringComparison.Ordinal) ||
                !orderingFormat.Contains("{2}", StringComparison.Ordinal) ||
                !RenderChild(sort.Source, languagePack, syntax, parentPrecedence: 0, isRightOperand: false, out var renderedSortSource) ||
                !RenderChild(sort.Key, languagePack, syntax, parentPrecedence: 0, isRightOperand: false, out var renderedSortKey))
            {
                return false;
            }

            rendered = orderingFormat
                .Replace("{0}", renderedSortSource, StringComparison.Ordinal)
                .Replace("{1}", sort.ItemName, StringComparison.Ordinal)
                .Replace("{2}", renderedSortKey, StringComparison.Ordinal);
        }
        else
        {
            rendered = string.Empty;
            precedence = RenderPrecedence.Primary;
            return false;
        }

        return RenderedLengthGuard.WithinLimit(rendered);
    }

    /// <summary>Renders one child expression at the precedence its format declares.</summary>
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
