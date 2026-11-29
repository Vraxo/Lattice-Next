using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>
/// Plans collection operations: accumulation, map, filter, dictionary mapping, sorting, and dictionary iteration.
/// </summary>
internal static class CollectionPlanner
{
    internal static bool TryPlanDictionaryIteration(
        DictionaryIterationRequirement iteration,
        int depth,
        HashSet<string> defined,
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
    {
        error = null;
        if (!ExpressionAvailabilityValidator.TryRequireAvailable(iteration.Source, defined, out error))
        {
            return false;
        }

        if (!NameValidator.TryRequireIdentifier(iteration.KeyName, pack, "dictionary key item", out error) ||
            !NameValidator.TryRequireIdentifier(iteration.ValueName, pack, "dictionary value item", out error))
        {
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(iteration.Source, pack, out var renderedSource))
        {
            error = $"The '{pack.Language}' language pack cannot render the iterated dictionary.";
            return false;
        }

        string effect;
        switch (depth)
        {
            case 0:
                effect = "emit-dictionary-loop-header";
                break;
            case 1:
                effect = "emit-indented-dictionary-loop-header";
                break;
            case 2:
                effect = "emit-double-indented-dictionary-loop-header";
                break;
            default:
                error = $"Program statements support at most {PlanLimits.MaximumDepth} levels of nested blocks.";
                return false;
        }

        var bindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add("key", iteration.KeyName)
            .Add("value", iteration.ValueName)
            .Add("iterable", renderedSource);
        if (!StatementEmitter.TryEmit(
                pack,
                pipeline,
                effect,
                argumentKind: "dictionary-loop-header",
                argumentValue: renderedSource,
                bindings,
                depth,
                defined,
                planned,
                out error))
        {
            return false;
        }

        var bodyDefined = new HashSet<string>(defined, StringComparer.Ordinal)
        {
            iteration.KeyName,
            iteration.ValueName
        };
        if (!RequirementPlanner.TryPlanRequirements(iteration.Body, depth + 1, bodyDefined, pack, pipeline, planned, out error) ||
            !StatementEmitter.TryCloseBlock(depth + 1, pack, pipeline, planned, out error))
        {
            return false;
        }

        // Neither item name is definitely assigned when the source may be empty.
        return true;
    }

    internal static bool TryPlanAccumulation(
        AccumulationRequirement accumulation,
        int depth,
        HashSet<string> defined,
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
    {
        error = null;
        if (!ExpressionAvailabilityValidator.TryRequireAvailable(accumulation.Source, defined, out error) ||
            !ExpressionAvailabilityValidator.TryRequireAvailable(accumulation.InitialValue, defined, out error))
        {
            return false;
        }

        if (!ExpressionAvailabilityValidator.TryRequireAvailable(
                accumulation.Update,
                defined,
                out error,
                accumulation.AccumulatorName,
                accumulation.ItemName))
        {
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(accumulation.Source, pack, out var renderedSource))
        {
            error = $"The '{pack.Language}' language pack cannot render the accumulated collection.";
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(accumulation.InitialValue, pack, out var renderedInitial))
        {
            error = $"The '{pack.Language}' language pack cannot render the accumulator's initial value.";
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(accumulation.Update, pack, out var renderedUpdate))
        {
            error = $"The '{pack.Language}' language pack cannot render the accumulator update.";
            return false;
        }

        if (!StatementEmitter.TryEmitAssignment(
                accumulation.AccumulatorName,
                renderedInitial,
                depth,
                defined,
                pack,
                pipeline,
                planned,
                out error))
        {
            return false;
        }

        var loopDefined = new HashSet<string>(defined, StringComparer.Ordinal)
        {
            accumulation.AccumulatorName
        };
        if (!StatementEmitter.TryEmitLoopHeader(
                accumulation.ItemName,
                renderedSource,
                depth,
                loopDefined,
                pack,
                pipeline,
                planned,
                out error))
        {
            return false;
        }

        var bodyDefined = new HashSet<string>(loopDefined, StringComparer.Ordinal)
        {
            accumulation.ItemName
        };
        if (!StatementEmitter.TryEmitAssignment(
                accumulation.AccumulatorName,
                renderedUpdate,
                depth + 1,
                bodyDefined,
                pack,
                pipeline,
                planned,
                out error))
        {
            return false;
        }

        defined.Add(accumulation.AccumulatorName);
        defined.Add(accumulation.ItemName);
        return true;
    }

    internal static bool TryPlanCollectionExpression(
        string resultName,
        string itemName,
        SemanticExpression source,
        SemanticExpression itemExpression,
        string itemBindingName,
        string argumentKind,
        string operationWord,
        int depth,
        HashSet<string> defined,
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
    {
        error = null;
        if (!ExpressionAvailabilityValidator.TryRequireAvailable(source, defined, out error) ||
            !ExpressionAvailabilityValidator.TryRequireAvailable(itemExpression, defined, out error, itemName))
        {
            return false;
        }

        if (!NameValidator.TryRequireIdentifier(resultName, pack, $"{operationWord} result", out error) ||
            !NameValidator.TryRequireIdentifier(itemName, pack, $"{operationWord} item", out error))
        {
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(source, pack, out var renderedSource))
        {
            error = $"The '{pack.Language}' language pack cannot render the {operationWord} source.";
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(itemExpression, pack, out var renderedItemExpression))
        {
            error = $"The '{pack.Language}' language pack cannot render the {operationWord} expression.";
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
                error = $"Program statements support at most {PlanLimits.MaximumDepth} levels of nested blocks.";
                return false;
        }

        var bindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add("target", resultName)
            .Add("variable", itemName)
            .Add("iterable", renderedSource)
            .Add(itemBindingName, renderedItemExpression);
        if (!StatementEmitter.TryEmit(
                pack,
                pipeline,
                effect,
                argumentKind,
                resultName,
                bindings,
                depth,
                defined,
                planned,
                out error))
        {
            return false;
        }

        defined.Add(resultName);
        return true;
    }

    /// <summary>
    /// Plans a dictionary comprehension: the key and value expressions are rendered over the bound item and the
    /// pack supplies the braces, the separators, and the comprehension clause.
    /// </summary>
    internal static bool TryPlanDictionaryMap(
        DictionaryMapRequirement dictionaryMap,
        int depth,
        HashSet<string> defined,
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
    {
        error = null;
        if (!ExpressionAvailabilityValidator.TryRequireAvailable(dictionaryMap.Source, defined, out error) ||
            !ExpressionAvailabilityValidator.TryRequireAvailable(dictionaryMap.Value, defined, out error, dictionaryMap.ItemName))
        {
            return false;
        }

        if (!NameValidator.TryRequireIdentifier(dictionaryMap.ResultName, pack, "dictionary result", out error) ||
            !NameValidator.TryRequireIdentifier(dictionaryMap.ItemName, pack, "dictionary item", out error))
        {
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(dictionaryMap.Source, pack, out var renderedSource) ||
            !SemanticExpressionRenderer.TryRender(dictionaryMap.Value, pack, out var renderedValue))
        {
            error = $"The '{pack.Language}' language pack cannot render a requested dictionary mapping.";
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
        if (!StatementEmitter.TryEmit(
                pack,
                pipeline,
                effect,
                argumentKind: "dictionary-map-binding",
                argumentValue: dictionaryMap.ResultName,
                bindings,
                depth,
                defined,
                planned,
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
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
    {
        error = null;
        if (!ExpressionAvailabilityValidator.TryRequireAvailable(sort.Source, defined, out error) ||
            !ExpressionAvailabilityValidator.TryRequireAvailable(sort.Key, defined, out error, sort.ItemName))
        {
            return false;
        }

        if (!NameValidator.TryRequireIdentifier(sort.ResultName, pack, "sorted result", out error) ||
            !NameValidator.TryRequireIdentifier(sort.ItemName, pack, "sorted item", out error))
        {
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(sort.Source, pack, out var renderedSource) ||
            !SemanticExpressionRenderer.TryRender(sort.Key, pack, out var renderedKey))
        {
            error = $"The '{pack.Language}' language pack cannot render the requested sort.";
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
                error = $"Program statements support at most {PlanLimits.MaximumDepth} levels of nested blocks.";
                return false;
        }

        var bindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add("target", sort.ResultName)
            .Add("variable", sort.ItemName)
            .Add("iterable", renderedSource)
            .Add("key", renderedKey);
        if (!StatementEmitter.TryEmit(
                pack,
                pipeline,
                effect,
                argumentKind,
                sort.ResultName,
                bindings,
                depth,
                defined,
                planned,
                out error))
        {
            return false;
        }

        defined.Add(sort.ResultName);
        return true;
    }
}
