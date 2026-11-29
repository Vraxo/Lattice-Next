using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>
/// Plans bindings and in-place updates of variables and elements.
/// </summary>
internal static class AssignmentPlanner
{
    internal static bool TryPlanAssignment(
        AssignmentRequirement assignment,
        int depth,
        HashSet<string> defined,
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
    {
        error = null;
        if (!ExpressionAvailabilityValidator.TryRequireAvailable(assignment.Value, defined, out error))
        {
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(assignment.Value, pack, out var rendered))
        {
            error = $"The '{pack.Language}' language pack cannot render the value assigned to " +
                $"'{assignment.VariableName}'.";
            return false;
        }

        if (!StatementEmitter.TryEmitAssignment(
                assignment.VariableName,
                rendered,
                depth,
                defined,
                pack,
                pipeline,
                planned,
                out error))
        {
            return false;
        }

        defined.Add(assignment.VariableName);
        return true;
    }

    /// <summary>
    /// Plans an update of one element: the target is an ordinary expression the pack already spells, so the
    /// same emit operations serve a name and an element alike.
    /// </summary>
    internal static bool TryPlanElementAssignment(
        ElementAssignmentRequirement element,
        int depth,
        HashSet<string> defined,
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
    {
        error = null;
        if (!ExpressionAvailabilityValidator.TryRequireAvailable(element.Target, defined, out error) ||
            !ExpressionAvailabilityValidator.TryRequireAvailable(element.Value, defined, out error))
        {
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(element.Target, pack, out var renderedTarget) ||
            !SemanticExpressionRenderer.TryRender(element.Value, pack, out var renderedValue))
        {
            error = "The language pack cannot render the requested element update.";
            return false;
        }

        return StatementEmitter.TryEmitAssignment(
            renderedTarget,
            renderedValue,
            depth,
            defined,
            pack,
            pipeline,
            planned,
            out error,
            targetIsIdentifier: false);
    }

    /// <summary>
    /// Plans an in-place update: the pack supplies the compound operator symbol, so no target-language
    /// punctuation is decided here.
    /// </summary>
    internal static bool TryPlanAugmentedAssignment(
        AugmentedAssignmentRequirement update,
        int depth,
        HashSet<string> defined,
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
    {
        error = null;
        if (!ExpressionAvailabilityValidator.TryRequireAvailable(update.Target, defined, out error) ||
            !ExpressionAvailabilityValidator.TryRequireAvailable(update.Value, defined, out error))
        {
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(update.Target, pack, out var renderedTarget) ||
            !SemanticExpressionRenderer.TryRender(update.Value, pack, out var renderedValue) ||
            !SemanticExpressionRenderer.TryRenderOperator(update.Operator, pack, out var renderedOperator))
        {
            error = "The language pack cannot render the requested in-place update.";
            return false;
        }

        string effect;
        switch (depth)
        {
            case 0:
                effect = "emit-augmented-assignment";
                break;
            case 1:
                effect = "emit-indented-augmented-assignment";
                break;
            case 2:
                effect = "emit-double-indented-augmented-assignment";
                break;
            case 3:
                effect = "emit-triple-indented-augmented-assignment";
                break;
            default:
                error = $"Program statements support at most {PlanLimits.MaximumDepth} levels of nested blocks.";
                return false;
        }

        var bindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add("target", renderedTarget)
            .Add("operator", renderedOperator)
            .Add("expression", renderedValue);
        return StatementEmitter.TryEmit(
            pack,
            pipeline,
            effect,
            argumentKind: "augmented-assignment",
            argumentValue: renderedTarget,
            bindings,
            depth,
            defined,
            planned,
            out error);
    }
}
