namespace Lattice.Core.Generation;

/// <summary>
/// Reports uses of values before any requirement defines them.
/// </summary>
internal static class ExpressionAvailabilityValidator
{
    internal static bool TryRequireAvailable(
        SemanticExpression expression,
        IReadOnlySet<string> defined,
        out string? error,
        params string[] boundByRequirement)
    {
        error = null;
        var bound = boundByRequirement;
        foreach (var name in SemanticExpressionAnalysis.GetBoundNames(expression))
        {
            if (!bound.Contains(name, StringComparer.Ordinal))
            {
                bound = [.. bound, name];
            }
        }

        foreach (var name in SemanticExpressionAnalysis.GetReferencedNames(expression))
        {
            if (!defined.Contains(name) &&
                !bound.Contains(name, StringComparer.Ordinal))
            {
                error = $"The program uses the value '{name}' before any requirement defines it.";
                return false;
            }
        }

        return true;
    }
}
