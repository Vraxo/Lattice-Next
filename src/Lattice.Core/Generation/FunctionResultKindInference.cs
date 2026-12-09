using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticFactValueReader;

namespace Lattice.Core.Generation;

internal static class FunctionResultKindInference
{
    /// <summary>
    /// Infers the result kind a group of declarations states: every returned value must agree on one
    /// known kind, and an undeclared result leaves the kind unknown.
    /// </summary>
    internal static SemanticValueKind? InferResultKind(
        ImmutableArray<SemanticExpression>.Builder returned)
    {
        if (returned.Count == 0)
        {
            return null;
        }

        SemanticValueKind? result = null;
        foreach (var expression in returned)
        {
            var kind = SemanticValueKindAnalysis.Infer(
                expression,
                ImmutableDictionary.Create<string, SemanticValueKind>(StringComparer.Ordinal),
                ImmutableDictionary.Create<string, SemanticValueKind>(StringComparer.Ordinal));
            if (kind is not { } known)
            {
                return null;
            }

            if (result is { } declared && declared != known)
            {
                return null;
            }

            result = known;
        }

        return result;
    }
}
