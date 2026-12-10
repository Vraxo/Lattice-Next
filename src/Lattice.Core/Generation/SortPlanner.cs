using System.Collections.Immutable;

namespace Lattice.Core.Generation;

internal static class SortPlanner
{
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
