namespace Lattice.Core.Generation;

/// <summary>Spells the two call shapes: a plain function call and a call on a member-access target.</summary>
internal static class CallSyntaxSpeller
{
    internal delegate bool ExpressionRenderer(SemanticExpression expression, out string rendered);

    /// <summary>Spells a call on an already rendered target, as <c>target.method(args)</c>.</summary>
    internal static bool TrySpellMethodCall(
        GenerationInputSyntax syntax,
        string method,
        string renderedTarget,
        string renderedArguments,
        out string rendered)
    {
        rendered = string.Empty;
        if (syntax.MemberAccessFormat is not { } memberAccessFormat)
        {
            return false;
        }

        var format = syntax.FunctionCallFormat;
        rendered = renderedTarget + memberAccessFormat.Separator + method +
            format.OpeningDelimiter + renderedArguments + format.ClosingDelimiter;
        return true;
    }

    /// <summary>Spells a plain call, as <c>name(args)</c>.</summary>
    internal static bool TrySpellCall(
        GenerationInputSyntax syntax,
        string name,
        string renderedArguments,
        out string rendered)
    {
        rendered = string.Empty;
        if (!InputSyntaxLexicalReader.IsIdentifier(name, syntax))
        {
            return false;
        }

        var format = syntax.FunctionCallFormat;
        rendered = name + format.OpeningDelimiter + renderedArguments + format.ClosingDelimiter;
        return rendered.Length <= RenderLimit.MaximumRenderedLength;
    }
}
