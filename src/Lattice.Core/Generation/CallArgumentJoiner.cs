using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>Joins already rendered call arguments with the separator the pack uses for rendering.</summary>
internal static class CallArgumentJoiner
{
    internal delegate bool ArgumentRenderer(SemanticExpression argument, out string rendered);

    internal static bool TryJoin(
        ImmutableArray<SemanticExpression> arguments,
        GenerationInputSyntax syntax,
        ArgumentRenderer renderArgument,
        out string rendered)
    {
        rendered = string.Empty;
        var format = syntax.FunctionCallFormat;
        var parts = new List<string>(arguments.Length);
        foreach (var argument in arguments)
        {
            if (!renderArgument(argument, out var renderedArgument))
            {
                return false;
            }

            parts.Add(renderedArgument);
        }

        var separator = format.RenderingArgumentSeparator ?? format.ArgumentSeparator;
        rendered = string.Join(separator, parts);
        return rendered.Length <= RenderLimit.MaximumRenderedLength;
    }
}
