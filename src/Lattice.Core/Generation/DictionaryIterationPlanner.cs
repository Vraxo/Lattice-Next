using System.Collections.Immutable;

namespace Lattice.Core.Generation;

internal static class DictionaryIterationPlanner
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
}
