using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticFactValueReader;

namespace Lattice.Core.Generation;

internal static class FunctionTemplateResultReader
{
    /// <summary>
    /// Builds the text a declaration returns when it embeds one parameter between captured fragments.
    /// </summary>
    internal static bool TryBuildTemplateResult(
        SequenceSemanticFact fact,
        string parameterName,
        out ReturnRequirement? requirement,
        out string? error)
    {
        requirement = null;
        error = null;
        if (!fact.Values.TryGetValue(FunctionFactIds.TemplatePrefixValueId, out var prefix) ||
            !fact.Values.TryGetValue(FunctionFactIds.TemplateSuffixValueId, out var suffix))
        {
            error = "A generic text template requires the fragments that surround the embedded value.";
            return false;
        }

        requirement = new ReturnRequirement(new SemanticTextTemplateExpression(
            [
                new SemanticTextExpression(prefix),
                new SemanticNameExpression(parameterName),
                new SemanticTextExpression(suffix)
            ]));
        return true;
    }
}
