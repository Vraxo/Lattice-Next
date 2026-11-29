using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>
/// Plans iteration and repetition requirements and early loop exits (continue, break).
/// </summary>
internal static class LoopPlanner
{
    internal static bool TryPlanWhile(
        WhileRequirement repetition,
        int depth,
        HashSet<string> defined,
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
    {
        error = null;
        if (depth >= PlanLimits.MaximumDepth - 1 || repetition.Body.IsDefaultOrEmpty)
        {
            error = "A while requirement needs a body within the supported nesting depth.";
            return false;
        }

        if (!SemanticExpressionAnalysis.IsValid(repetition.Condition) ||
            !SemanticValueKindAnalysis.IsCompatible(
                SemanticValueKindAnalysis.Infer(repetition.Condition,
                    ImmutableDictionary<string, SemanticValueKind>.Empty,
                    ImmutableDictionary<string, SemanticValueKind>.Empty),
                SemanticValueKind.Boolean))
        {
            error = "A while requirement needs a valid boolean condition.";
            return false;
        }

        if (!ExpressionAvailabilityValidator.TryRequireAvailable(repetition.Condition, defined, out error))
        {
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(repetition.Condition, pack, out var condition))
        {
            error = $"The '{pack.Language}' language pack cannot render a while condition.";
            return false;
        }

        var effect = depth switch
        {
            0 => "emit-while-header",
            1 => "emit-indented-while-header",
            _ => "emit-double-indented-while-header"
        };
        var bindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal).Add("condition", condition);
        if (!StatementEmitter.TryEmit(pack, pipeline, effect, "condition", condition, bindings,
                depth, defined, planned, out error))
        {
            return false;
        }

        // A pre-test loop may run zero times. Updates to existing bindings remain available,
        // but names first introduced inside the body are not definite bindings after the loop.
        var bodyDefined = new HashSet<string>(defined, StringComparer.Ordinal);
        return RequirementPlanner.TryPlanRequirements(repetition.Body, depth + 1, bodyDefined, pack, pipeline, planned, out error) &&
            StatementEmitter.TryCloseBlock(depth + 1, pack, pipeline, planned, out error);
    }

    internal static bool TryPlanIteration(
        IterationRequirement iteration,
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

        if (!SemanticExpressionRenderer.TryRender(iteration.Source, pack, out var renderedSource))
        {
            error = $"The '{pack.Language}' language pack cannot render the iterated collection.";
            return false;
        }

        if (!StatementEmitter.TryEmitLoopHeader(
                iteration.ItemName,
                renderedSource,
                depth,
                defined,
                pack,
                pipeline,
                planned,
                out error))
        {
            return false;
        }

        var bodyDefined = new HashSet<string>(defined, StringComparer.Ordinal) { iteration.ItemName };
        if (!RequirementPlanner.TryPlanRequirements(iteration.Body, depth + 1, bodyDefined, pack, pipeline, planned, out error) ||
            !StatementEmitter.TryCloseBlock(depth + 1, pack, pipeline, planned, out error))
        {
            return false;
        }

        // The source may be empty, so the loop does not definitely introduce its item binding.
        return true;
    }

    /// <summary>
    /// Plans the statement that ends the current element's work in an enclosing iteration. The statement is
    /// asked for at the depth of the surrounding body, so the pack spells its indentation like any other.
    /// </summary>
    internal static bool TryPlanContinue(
        int depth,
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
    {
        error = null;
        string effect;
        switch (depth)
        {
            case 0:
                effect = "emit-continue";
                break;
            case 1:
                effect = "emit-indented-continue";
                break;
            case 2:
                effect = "emit-double-indented-continue";
                break;
            case 3:
                effect = "emit-triple-indented-continue";
                break;
            default:
                error = $"Program statements support at most {PlanLimits.MaximumDepth} levels of nested blocks.";
                return false;
        }

        return StatementEmitter.TryEmit(
            pack,
            pipeline,
            effect,
            argumentKind: "none",
            argumentValue: "continue",
            ImmutableDictionary<string, string>.Empty.WithComparers(StringComparer.Ordinal),
            depth,
            new HashSet<string>(StringComparer.Ordinal),
            planned,
            out error);
    }

    internal static bool TryPlanBreak(
        int depth,
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
    {
        error = null;
        string effect;
        switch (depth)
        {
            case 0:
                effect = "emit-break";
                break;
            case 1:
                effect = "emit-indented-break";
                break;
            case 2:
                effect = "emit-double-indented-break";
                break;
            case 3:
                effect = "emit-triple-indented-break";
                break;
            default:
                error = $"Program statements support at most {PlanLimits.MaximumDepth} levels of nested blocks.";
                return false;
        }

        return StatementEmitter.TryEmit(
            pack,
            pipeline,
            effect,
            argumentKind: "none",
            argumentValue: "break",
            ImmutableDictionary<string, string>.Empty.WithComparers(StringComparer.Ordinal),
            depth,
            new HashSet<string>(StringComparer.Ordinal),
            planned,
            out error);
    }
}
