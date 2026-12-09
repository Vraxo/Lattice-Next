using System.Collections.Immutable;
using System.Globalization;

namespace Lattice.Core.Generation;

/// <summary>Spells calls, API expressions, placeholder mappings, conversions, totals, and interpolated text.</summary>
internal static class CallExpressionRenderer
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
        if (expression is SemanticFunctionCallExpression call)
        {
            if (!RenderCallSyntax(call, languagePack, syntax, out rendered))
            {
                return false;
            }
        }
        else if (expression is SemanticPlaceholderMappingExpression placeholder)
        {
            if (languagePack.PlaceholderMappingFormat is not { } placeholderFormat ||
                !placeholderFormat.Contains("{0}", StringComparison.Ordinal))
            {
                return false;
            }

            rendered = placeholderFormat.Replace("{0}", placeholder.Note, StringComparison.Ordinal);
        }
        else if (expression is SemanticApiExpression api)
        {
            var apiFormat = languagePack.ApiExpressionFormats.IsDefaultOrEmpty
                ? null
                : languagePack.ApiExpressionFormats.FirstOrDefault(format =>
                    string.Equals(format.Contract, api.Contract, StringComparison.Ordinal));
            if (apiFormat is null || string.IsNullOrEmpty(apiFormat.Format) ||
                apiFormat.ArgumentCount != api.Arguments.Length)
            {
                return false;
            }

            var apiArguments = new object[api.Arguments.Length];
            for (var index = 0; index < api.Arguments.Length; index++)
            {
                if (!RenderChild(
                    api.Arguments[index],
                    languagePack,
                    syntax,
                    parentPrecedence: 0,
                    isRightOperand: false,
                    out var argument))
                {
                    return false;
                }

                apiArguments[index] = argument;
            }

            try
            {
                rendered = string.Format(CultureInfo.InvariantCulture, apiFormat.Format, apiArguments);
            }
            catch (FormatException)
            {
                return false;
            }
        }
        else if (expression is SemanticTotalExpression total)
        {
            if (!RenderTotalSyntax(total, languagePack, syntax, out rendered))
            {
                return false;
            }
        }
        else if (expression is SemanticArgumentsExpression arguments)
        {
            if (!LiteralItemJoiner.TryJoin(
                arguments.Values,
                ", ",
                (SemanticExpression item, out string itemRendered) =>
                    RenderChild(item, languagePack, syntax, parentPrecedence: 0, isRightOperand: false, out itemRendered),
                out var renderedArguments))
            {
                return false;
            }

            rendered = renderedArguments;
        }
        else if (expression is SemanticMethodCallExpression methodCall)
        {
            if (!RenderMethodCallSyntax(methodCall, languagePack, syntax, out rendered))
            {
                return false;
            }
        }
        else if (expression is SemanticConversionExpression conversion)
        {
            if (!RenderChild(
                conversion.Value,
                languagePack,
                syntax,
                parentPrecedence: 0,
                isRightOperand: false,
                out var converted) ||
                !ConversionFormatRenderer.TryFormatConversion(conversion.Target, converted, languagePack, out rendered))
            {
                return false;
            }
        }
        else if (expression is SemanticTextTemplateExpression template)
        {
            if (!InterpolatedTextRenderer.TryRenderTemplate(
                template,
                languagePack,
                (SemanticExpression part, out string partRendered) =>
                    RenderChild(part, languagePack, syntax, parentPrecedence: 0, isRightOperand: false, out partRendered),
                out rendered))
            {
                return false;
            }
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

    private static bool RenderCallSyntax(
        SemanticFunctionCallExpression call,
        GenerationLanguagePack languagePack,
        GenerationInputSyntax syntax,
        out string rendered)
    {
        rendered = string.Empty;
        if (!InputSyntaxLexicalReader.IsIdentifier(call.Name, syntax))
        {
            return false;
        }

        if (!CallArgumentJoiner.TryJoin(
            call.Arguments,
            syntax,
            (SemanticExpression argument, out string renderedArgument) =>
                RenderChild(argument, languagePack, syntax, parentPrecedence: 0, isRightOperand: false, out renderedArgument),
            out var arguments))
        {
            return false;
        }

        return CallSyntaxSpeller.TrySpellCall(syntax, call.Name, arguments, out rendered);
    }

    private static bool RenderMethodCallSyntax(
        SemanticMethodCallExpression call,
        GenerationLanguagePack languagePack,
        GenerationInputSyntax syntax,
        out string rendered)
    {
        rendered = string.Empty;
        if (!InputSyntaxLexicalReader.IsIdentifier(call.Method, syntax) ||
            syntax.MemberAccessFormat is not { } memberAccessFormat ||
            !RenderChild(
                call.Target,
                languagePack,
                syntax,
                RenderPrecedence.Primary,
                isRightOperand: false,
                out var target) ||
            !CallArgumentJoiner.TryJoin(
                call.Arguments,
                syntax,
                (SemanticExpression argument, out string renderedArgument) =>
                    RenderChild(argument, languagePack, syntax, parentPrecedence: 0, isRightOperand: false, out renderedArgument),
                out var arguments))
        {
            return false;
        }

        return CallSyntaxSpeller.TrySpellMethodCall(syntax, call.Method, target, arguments, out rendered);
    }

    private static bool RenderTotalSyntax(
        SemanticTotalExpression total,
        GenerationLanguagePack languagePack,
        GenerationInputSyntax syntax,
        out string rendered)
    {
        rendered = string.Empty;
        if (!RenderChild(
            total.Source,
            languagePack,
            syntax,
            parentPrecedence: 0,
            isRightOperand: false,
            out var renderedSource))
        {
            return false;
        }

        return FormatPlaceholderExpander.TryExpandTotal(languagePack, renderedSource, out rendered);
    }
}
