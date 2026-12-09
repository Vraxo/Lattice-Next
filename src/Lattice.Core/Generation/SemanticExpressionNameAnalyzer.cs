using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>Public queries over an expression's bound, referenced, and called names.</summary>
internal static class SemanticExpressionNameAnalyzer
{
    public static bool ReferencesOnlyAvailableNames(
        SemanticExpression expression,
        HashSet<string> availableNames,
        bool allowFunctionCalls = false,
        HashSet<string>? availableFunctions = null) =>
        SemanticExpressionValidator.IsValid(expression) &&
        SemanticExpressionNameAvailability.ReferencesOnlyAvailableNamesCore(expression, availableNames, allowFunctionCalls, availableFunctions);

    public static bool ReferencesAnyName(
        SemanticExpression expression,
        IEnumerable<string> names,
        StringComparer? comparer = null)
    {
        if (!SemanticExpressionValidator.IsValid(expression))
        {
            return false;
        }

        var available = names.ToHashSet(comparer ?? StringComparer.OrdinalIgnoreCase);
        return SemanticExpressionNameAvailability.ReferencesAnyNameCore(expression, available);
    }

    public static ImmutableArray<string> GetFunctionNames(SemanticExpression expression)
    {
        if (!SemanticExpressionValidator.IsValid(expression))
        {
            return ImmutableArray<string>.Empty;
        }

        var names = ImmutableArray.CreateBuilder<string>();
        SemanticFunctionNameCollector.CollectFunctionNames(expression, names);
        return names.ToImmutable();
    }

    public static ImmutableArray<string> GetReferencedNames(SemanticExpression expression)
    {
        if (!SemanticExpressionValidator.IsValid(expression))
        {
            return ImmutableArray<string>.Empty;
        }

        var names = ImmutableArray.CreateBuilder<string>();
        SemanticReferencedNameCollector.CollectReferencedNames(expression, names);
        return names.ToImmutable();
    }

    public static ImmutableArray<string> GetBoundNames(SemanticExpression expression)
    {
        if (!SemanticExpressionValidator.IsValid(expression))
        {
            return ImmutableArray<string>.Empty;
        }

        var names = ImmutableArray.CreateBuilder<string>();
        SemanticBoundNameCollector.CollectBoundNames(expression, names);
        return names.ToImmutable();
    }
}
