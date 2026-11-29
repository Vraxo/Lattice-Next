using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>
/// Plans try/handler blocks and raise requirements.
/// </summary>
internal static class ExceptionPlanner
{
    internal static bool TryPlanTry(
        TryRequirement attempt,
        int depth,
        HashSet<string> defined,
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
    {
        error = null;
        if (depth > PlanLimits.MaximumDepth)
        {
            error = $"Program statements support at most {PlanLimits.MaximumDepth} levels of nested blocks.";
            return false;
        }

        string effect;
        switch (depth)
        {
            case 0:
                effect = "emit-try-header";
                break;
            case 1:
                effect = "emit-indented-try-header";
                break;
            default:
                effect = "emit-double-indented-try-header";
                break;
        }

        if (!StatementEmitter.TryEmit(
                pack,
                pipeline,
                effect,
                argumentKind: "try-header",
                argumentValue: "try",
                ImmutableDictionary<string, string>.Empty.WithComparers(StringComparer.Ordinal),
                depth,
                defined,
                planned,
                out error))
        {
            return false;
        }

        var attemptDefined = new HashSet<string>(defined, StringComparer.Ordinal);
        if (!RequirementPlanner.TryPlanRequirements(
                attempt.Body,
                depth + 1,
                attemptDefined,
                pack,
                pipeline,
                planned,
                out error))
        {
            return false;
        }

        foreach (var handler in attempt.Handlers)
        {
            if (!ExceptionPlanner.TryPlanHandler(handler, depth, defined, pack, pipeline, planned, out error))
            {
                return false;
            }
        }

        if (attempt.ResultName is not { } resultName)
        {
            return true;
        }

        if (!attemptDefined.Contains(resultName))
        {
            error = $"The handled attempt never binds its result '{resultName}' inside the attempted body.";
            return false;
        }

        defined.Add(resultName);
        return true;
    }

    internal static bool TryPlanHandler(
        HandlerRequirement handler,
        int depth,
        HashSet<string> defined,
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
    {
        error = null;
        if (!NameValidator.TryRequireQualifiedName(handler.ErrorType, pack, "handled error type", out var errorType, out error))
        {
            return false;
        }

        string effect;
        switch (depth)
        {
            case 0:
                effect = "emit-handler-header";
                break;
            case 1:
                effect = "emit-indented-handler-header";
                break;
            default:
                effect = "emit-double-indented-handler-header";
                break;
        }

        var bindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add("error-type", errorType);
        if (!StatementEmitter.TryEmit(
                pack,
                pipeline,
                effect,
                argumentKind: "handler-header",
                argumentValue: errorType,
                bindings,
                depth,
                defined,
                planned,
                out error))
        {
            return false;
        }

        return RequirementPlanner.TryPlanRequirements(
            handler.Body,
            depth + 1,
            new HashSet<string>(defined, StringComparer.Ordinal),
            pack,
            pipeline,
            planned,
            out error);
    }

    internal static bool TryPlanRaise(
        RaiseRequirement raise,
        int depth,
        HashSet<string> defined,
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
    {
        error = null;
        if (!NameValidator.TryRequireIdentifier(raise.ErrorType, pack, "raised error type", out error))
        {
            return false;
        }

        if (raise.Condition is not { } condition)
        {
            return ExceptionPlanner.TryEmitRaise(raise.ErrorType, depth, defined, pack, pipeline, planned, out error);
        }

        if (depth >= PlanLimits.MaximumDepth)
        {
            error = $"Program statements support at most {PlanLimits.MaximumDepth} levels of nested blocks.";
            return false;
        }

        if (!ExpressionAvailabilityValidator.TryRequireAvailable(condition, defined, out error))
        {
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(condition, pack, out var renderedCondition))
        {
            error = $"The '{pack.Language}' language pack cannot render a raise condition.";
            return false;
        }

        string effect;
        switch (depth)
        {
            case 0:
                effect = "emit-conditional-header";
                break;
            case 1:
                effect = "emit-indented-conditional-header";
                break;
            default:
                effect = "emit-double-indented-conditional-header";
                break;
        }

        var bindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add("condition", renderedCondition);
        if (!StatementEmitter.TryEmit(
                pack,
                pipeline,
                effect,
                argumentKind: "condition",
                argumentValue: renderedCondition,
                bindings,
                depth,
                defined,
                planned,
                out error))
        {
            return false;
        }

        return ExceptionPlanner.TryEmitRaise(raise.ErrorType, depth + 1, defined, pack, pipeline, planned, out error);
    }

    internal static bool TryEmitRaise(
        string errorType,
        int depth,
        IReadOnlySet<string> defined,
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
    {
        string effect;
        switch (depth)
        {
            case 0:
                effect = "emit-raise";
                break;
            case 1:
                effect = "emit-indented-raise";
                break;
            case 2:
                effect = "emit-double-indented-raise";
                break;
            default:
                error = $"Program statements support at most {PlanLimits.MaximumDepth} levels of nested blocks.";
                return false;
        }

        var bindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add("error-type", errorType);
        return StatementEmitter.TryEmit(
            pack,
            pipeline,
            effect,
            argumentKind: "raise",
            argumentValue: errorType,
            bindings,
            depth,
            defined,
            planned,
            out error);
    }
}
