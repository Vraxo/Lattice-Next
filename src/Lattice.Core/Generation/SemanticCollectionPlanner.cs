using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticPlanningValidation;

namespace Lattice.Core.Generation;

/// <summary>
/// Plans collection-level bindings onto language-pack operations: accumulations, filters, maps,
/// dictionary mappings, and sorting.
/// </summary>
internal static class SemanticCollectionPlanner
{
    internal static bool TryPlanAccumulation(
        AccumulationRequirement accumulation,
        int depth,
        HashSet<string> defined,
        SemanticPlanningContext context,
        out string? error)
    {
        error = null;
        if (!TryRequireAvailable(accumulation.Source, defined, out error) ||
            !TryRequireAvailable(accumulation.InitialValue, defined, out error))
        {
            return false;
        }

        if (!TryRequireAvailable(
                accumulation.Update,
                defined,
                out error,
                accumulation.AccumulatorName,
                accumulation.ItemName))
        {
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(accumulation.Source, context.Pack, out var renderedSource))
        {
            error = $"The '{context.Pack.Language}' language pack cannot render the accumulated collection.";
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(accumulation.InitialValue, context.Pack, out var renderedInitial))
        {
            error = $"The '{context.Pack.Language}' language pack cannot render the accumulator's initial value.";
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(accumulation.Update, context.Pack, out var renderedUpdate))
        {
            error = $"The '{context.Pack.Language}' language pack cannot render the accumulator update.";
            return false;
        }

        if (!SemanticStatementPlanner.TryEmitAssignment(
                accumulation.AccumulatorName,
                renderedInitial,
                depth,
                defined,
                context,
                out error))
        {
            return false;
        }

        var loopDefined = new HashSet<string>(defined, StringComparer.Ordinal)
        {
            accumulation.AccumulatorName
        };
        if (!SemanticLoopPlanner.TryEmitLoopHeader(
                accumulation.ItemName,
                renderedSource,
                depth,
                loopDefined,
                context,
                out error))
        {
            return false;
        }

        var bodyDefined = new HashSet<string>(loopDefined, StringComparer.Ordinal)
        {
            accumulation.ItemName
        };
        if (!SemanticStatementPlanner.TryEmitAssignment(
                accumulation.AccumulatorName,
                renderedUpdate,
                depth + 1,
                bodyDefined,
                context,
                out error))
        {
            return false;
        }

        defined.Add(accumulation.AccumulatorName);
        defined.Add(accumulation.ItemName);
        return true;
    }

    internal static bool TryPlanFilter(
        FilterRequirement filter,
        int depth,
        HashSet<string> defined,
        SemanticPlanningContext context,
        out string? error) =>
        TryPlanCollectionExpression(
            filter.ResultName,
            filter.ItemName,
            filter.Source,
            filter.Predicate,
            "predicate",
            "filter-binding",
            "filter",
            depth,
            defined,
            context,
            out error);

    internal static bool TryPlanMap(
        MapRequirement map,
        int depth,
        HashSet<string> defined,
        SemanticPlanningContext context,
        out string? error) =>
        TryPlanCollectionExpression(
            map.ResultName,
            map.ItemName,
            map.Source,
            map.Value,
            "expression",
            "map-binding",
            "map",
            depth,
            defined,
            context,
            out error);

    /// <summary>
    /// Plans a dictionary comprehension: the key and value expressions are rendered over the bound item and the
    /// pack supplies the braces, the separators, and the comprehension clause.
    /// </summary>
    internal static bool TryPlanDictionaryMap(
        DictionaryMapRequirement dictionaryMap,
        int depth,
        HashSet<string> defined,
        SemanticPlanningContext context,
        out string? error)
    {
        error = null;
        if (!TryRequireAvailable(dictionaryMap.Source, defined, out error) ||
            !TryRequireAvailable(dictionaryMap.Value, defined, out error, dictionaryMap.ItemName))
        {
            return false;
        }

        if (!TryRequireIdentifier(dictionaryMap.ResultName, context.Pack, "dictionary result", out error) ||
            !TryRequireIdentifier(dictionaryMap.ItemName, context.Pack, "dictionary item", out error))
        {
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(dictionaryMap.Source, context.Pack, out var renderedSource) ||
            !SemanticExpressionRenderer.TryRender(dictionaryMap.Value, context.Pack, out var renderedValue))
        {
            error = $"The '{context.Pack.Language}' language pack cannot render a requested dictionary mapping.";
            return false;
        }

        string effect;
        switch (depth)
        {
            case 0:
                effect = "emit-dictionary-map-binding";
                break;
            case 1:
                effect = "emit-indented-dictionary-map-binding";
                break;
            case 2:
                effect = "emit-double-indented-dictionary-map-binding";
                break;
            default:
                error = "Program statements support at most 3 levels of nested blocks.";
                return false;
        }

        var bindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add("target", dictionaryMap.ResultName)
            .Add("key", dictionaryMap.ItemName)
            .Add("variable", dictionaryMap.ItemName)
            .Add("expression", renderedValue)
            .Add("iterable", renderedSource);
        if (!context.TryEmit(
                effect,
                argumentKind: "dictionary-map-binding",
                argumentValue: dictionaryMap.ResultName,
                bindings,
                depth,
                defined,
                out error))
        {
            return false;
        }

        defined.Add(dictionaryMap.ResultName);
        return true;
    }

    internal static bool TryPlanSort(
        SortRequirement sort,
        int depth,
        HashSet<string> defined,
        SemanticPlanningContext context,
        out string? error)
    {
        error = null;
        if (!TryRequireAvailable(sort.Source, defined, out error) ||
            !TryRequireAvailable(sort.Key, defined, out error, sort.ItemName))
        {
            return false;
        }

        if (!TryRequireIdentifier(sort.ResultName, context.Pack, "sorted result", out error) ||
            !TryRequireIdentifier(sort.ItemName, context.Pack, "sorted item", out error))
        {
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(sort.Source, context.Pack, out var renderedSource) ||
            !SemanticExpressionRenderer.TryRender(sort.Key, context.Pack, out var renderedKey))
        {
            error = $"The '{context.Pack.Language}' language pack cannot render the requested sort.";
            return false;
        }

        const string argumentKind = "sort-binding";
        var direction = sort.Descending ? "reverse-sort" : "sort";
        string effect;
        switch (depth)
        {
            case 0:
                effect = $"emit-{direction}-binding";
                break;
            case 1:
                effect = $"emit-indented-{direction}-binding";
                break;
            case 2:
                effect = $"emit-double-indented-{direction}-binding";
                break;
            default:
                error = $"Program statements support at most {SemanticPlanningContext.MaximumDepth} levels of nested blocks.";
                return false;
        }

        var bindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add("target", sort.ResultName)
            .Add("variable", sort.ItemName)
            .Add("iterable", renderedSource)
            .Add("key", renderedKey);
        if (!context.TryEmit(
                effect,
                argumentKind,
                sort.ResultName,
                bindings,
                depth,
                defined,
                out error))
        {
            return false;
        }

        defined.Add(sort.ResultName);
        return true;
    }

    private static bool TryPlanCollectionExpression(
        string resultName,
        string itemName,
        SemanticExpression source,
        SemanticExpression itemExpression,
        string itemBindingName,
        string argumentKind,
        string operationWord,
        int depth,
        HashSet<string> defined,
        SemanticPlanningContext context,
        out string? error)
    {
        error = null;
        if (!TryRequireAvailable(source, defined, out error) ||
            !TryRequireAvailable(itemExpression, defined, out error, itemName))
        {
            return false;
        }

        if (!TryRequireIdentifier(resultName, context.Pack, $"{operationWord} result", out error) ||
            !TryRequireIdentifier(itemName, context.Pack, $"{operationWord} item", out error))
        {
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(source, context.Pack, out var renderedSource))
        {
            error = $"The '{context.Pack.Language}' language pack cannot render the {operationWord} source.";
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(itemExpression, context.Pack, out var renderedItemExpression))
        {
            error = $"The '{context.Pack.Language}' language pack cannot render the {operationWord} expression.";
            return false;
        }

        string effect;
        switch (depth)
        {
            case 0:
                effect = $"emit-{argumentKind}";
                break;
            case 1:
                effect = $"emit-indented-{argumentKind}";
                break;
            case 2:
                effect = $"emit-double-indented-{argumentKind}";
                break;
            default:
                error = $"Program statements support at most {SemanticPlanningContext.MaximumDepth} levels of nested blocks.";
                return false;
        }

        var bindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add("target", resultName)
            .Add("variable", itemName)
            .Add("iterable", renderedSource)
            .Add(itemBindingName, renderedItemExpression);
        if (!context.TryEmit(
                effect,
                argumentKind,
                resultName,
                bindings,
                depth,
                defined,
                out error))
        {
            return false;
        }

        defined.Add(resultName);
        return true;
    }
}
