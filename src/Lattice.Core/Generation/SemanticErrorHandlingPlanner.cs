using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticPlanningValidation;

namespace Lattice.Core.Generation;

/// <summary>
/// Plans structured error handling and failure signaling: try blocks, typed exception handlers, and
/// unconditional or guarded error raises.
/// </summary>
internal static class SemanticErrorHandlingPlanner
{
    internal static bool TryPlanTry(
        TryRequirement attempt,
        int depth,
        HashSet<string> defined,
        SemanticPlanningContext context,
        out string? error)
    {
        error = null;
        if (depth > SemanticPlanningContext.MaximumDepth)
        {
            error = $"Program statements support at most {SemanticPlanningContext.MaximumDepth} levels of nested blocks.";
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

        if (!context.TryEmit(
                effect,
                argumentKind: "try-header",
                argumentValue: "try",
                ImmutableDictionary<string, string>.Empty.WithComparers(StringComparer.Ordinal),
                depth,
                defined,
                out error))
        {
            return false;
        }

        var attemptDefined = new HashSet<string>(defined, StringComparer.Ordinal);
        if (!SemanticRequirementPlanner.TryPlanRequirements(
                attempt.Body,
                depth + 1,
                attemptDefined,
                context,
                out error))
        {
            return false;
        }

        foreach (var handler in attempt.Handlers)
        {
            if (!TryPlanHandler(handler, depth, defined, context, out error))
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

    private static bool TryPlanHandler(
        HandlerRequirement handler,
        int depth,
        HashSet<string> defined,
        SemanticPlanningContext context,
        out string? error)
    {
        error = null;
        if (!TryRequireQualifiedName(handler.ErrorType, context.Pack, "handled error type", out var errorType, out error))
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
        if (!context.TryEmit(
                effect,
                argumentKind: "handler-header",
                argumentValue: errorType,
                bindings,
                depth,
                defined,
                out error))
        {
            return false;
        }

        return SemanticRequirementPlanner.TryPlanRequirements(
            handler.Body,
            depth + 1,
            new HashSet<string>(defined, StringComparer.Ordinal),
            context,
            out error);
    }

    internal static bool TryPlanRaise(
        RaiseRequirement raise,
        int depth,
        HashSet<string> defined,
        SemanticPlanningContext context,
        out string? error)
    {
        error = null;
        if (!TryRequireIdentifier(raise.ErrorType, context.Pack, "raised error type", out error))
        {
            return false;
        }

        if (raise.Condition is not { } condition)
        {
            return TryEmitRaise(raise.ErrorType, depth, defined, context, out error);
        }

        if (depth >= SemanticPlanningContext.MaximumDepth)
        {
            error = $"Program statements support at most {SemanticPlanningContext.MaximumDepth} levels of nested blocks.";
            return false;
        }

        if (!TryRequireAvailable(condition, defined, out error))
        {
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(condition, context.Pack, out var renderedCondition))
        {
            error = $"The '{context.Pack.Language}' language pack cannot render a raise condition.";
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
        if (!context.TryEmit(
                effect,
                argumentKind: "condition",
                argumentValue: renderedCondition,
                bindings,
                depth,
                defined,
                out error))
        {
            return false;
        }

        return TryEmitRaise(raise.ErrorType, depth + 1, defined, context, out error);
    }

    private static bool TryEmitRaise(
        string errorType,
        int depth,
        IReadOnlySet<string> defined,
        SemanticPlanningContext context,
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
                error = $"Program statements support at most {SemanticPlanningContext.MaximumDepth} levels of nested blocks.";
                return false;
        }

        var bindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add("error-type", errorType);
        return context.TryEmit(
            effect,
            argumentKind: "raise",
            argumentValue: errorType,
            bindings,
            depth,
            defined,
            out error);
    }
}
