using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticPlanningValidation;

namespace Lattice.Core.Generation;

/// <summary>
/// Plans loop constructs, loop-scoped bindings, and early-exit or skip statements onto
/// language-pack operations.
/// </summary>
internal static class SemanticLoopPlanner
{
    internal static bool TryPlanWhile(
        WhileRequirement repetition,
        int depth,
        HashSet<string> defined,
        SemanticPlanningContext context,
        out string? error)
    {
        error = null;
        if (depth >= SemanticPlanningContext.MaximumDepth - 1 || repetition.Body.IsDefaultOrEmpty)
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

        if (!TryRequireAvailable(repetition.Condition, defined, out error))
        {
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(repetition.Condition, context.Pack, out var condition))
        {
            error = $"The '{context.Pack.Language}' language pack cannot render a while condition.";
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
        if (!context.TryEmit(effect, "condition", condition, bindings, depth, defined, out error))
        {
            return false;
        }

        // A pre-test loop may run zero times. Updates to existing bindings remain available,
        // but names first introduced inside the body are not definite bindings after the loop.
        var bodyDefined = new HashSet<string>(defined, StringComparer.Ordinal);
        return SemanticRequirementPlanner.TryPlanRequirements(repetition.Body, depth + 1, bodyDefined, context, out error) &&
            context.TryCloseBlock(depth + 1, out error);
    }

    internal static bool TryPlanIteration(
        IterationRequirement iteration,
        int depth,
        HashSet<string> defined,
        SemanticPlanningContext context,
        out string? error)
    {
        error = null;
        if (!TryRequireAvailable(iteration.Source, defined, out error))
        {
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(iteration.Source, context.Pack, out var renderedSource))
        {
            error = $"The '{context.Pack.Language}' language pack cannot render the iterated collection.";
            return false;
        }

        if (!TryEmitLoopHeader(
                iteration.ItemName,
                renderedSource,
                depth,
                defined,
                context,
                out error))
        {
            return false;
        }

        var bodyDefined = new HashSet<string>(defined, StringComparer.Ordinal) { iteration.ItemName };
        if (!SemanticRequirementPlanner.TryPlanRequirements(iteration.Body, depth + 1, bodyDefined, context, out error) ||
            !context.TryCloseBlock(depth + 1, out error))
        {
            return false;
        }

        // The source may be empty, so the loop does not definitely introduce its item binding.
        return true;
    }

    internal static bool TryPlanDictionaryIteration(
        DictionaryIterationRequirement iteration,
        int depth,
        HashSet<string> defined,
        SemanticPlanningContext context,
        out string? error)
    {
        error = null;
        if (!TryRequireAvailable(iteration.Source, defined, out error))
        {
            return false;
        }

        if (!TryRequireIdentifier(iteration.KeyName, context.Pack, "dictionary key item", out error) ||
            !TryRequireIdentifier(iteration.ValueName, context.Pack, "dictionary value item", out error))
        {
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(iteration.Source, context.Pack, out var renderedSource))
        {
            error = $"The '{context.Pack.Language}' language pack cannot render the iterated dictionary.";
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
                error = $"Program statements support at most {SemanticPlanningContext.MaximumDepth} levels of nested blocks.";
                return false;
        }

        var bindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add("key", iteration.KeyName)
            .Add("value", iteration.ValueName)
            .Add("iterable", renderedSource);
        if (!context.TryEmit(
                effect,
                argumentKind: "dictionary-loop-header",
                argumentValue: renderedSource,
                bindings,
                depth,
                defined,
                out error))
        {
            return false;
        }

        var bodyDefined = new HashSet<string>(defined, StringComparer.Ordinal)
        {
            iteration.KeyName,
            iteration.ValueName
        };
        if (!SemanticRequirementPlanner.TryPlanRequirements(iteration.Body, depth + 1, bodyDefined, context, out error) ||
            !context.TryCloseBlock(depth + 1, out error))
        {
            return false;
        }

        // Neither item name is definitely assigned when the source may be empty.
        return true;
    }

    /// <summary>
    /// Plans the statement that ends the current element's work in an enclosing iteration. The statement is
    /// asked for at the depth of the surrounding body, so the pack spells its indentation like any other.
    /// </summary>
    internal static bool TryPlanContinue(
        int depth,
        SemanticPlanningContext context,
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
                error = $"Program statements support at most {SemanticPlanningContext.MaximumDepth} levels of nested blocks.";
                return false;
        }

        return context.TryEmit(
            effect,
            argumentKind: "none",
            argumentValue: "continue",
            ImmutableDictionary<string, string>.Empty.WithComparers(StringComparer.Ordinal),
            depth,
            new HashSet<string>(StringComparer.Ordinal),
            out error);
    }

    internal static bool TryPlanBreak(
        int depth,
        SemanticPlanningContext context,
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
                error = $"Program statements support at most {SemanticPlanningContext.MaximumDepth} levels of nested blocks.";
                return false;
        }

        return context.TryEmit(
            effect,
            argumentKind: "none",
            argumentValue: "break",
            ImmutableDictionary<string, string>.Empty.WithComparers(StringComparer.Ordinal),
            depth,
            new HashSet<string>(StringComparer.Ordinal),
            out error);
    }

    internal static bool TryEmitLoopHeader(
        string itemName,
        string renderedSource,
        int depth,
        IReadOnlySet<string> defined,
        SemanticPlanningContext context,
        out string? error)
    {
        error = null;
        if (!TryRequireIdentifier(itemName, context.Pack, "loop item", out error))
        {
            return false;
        }

        string effect;
        switch (depth)
        {
            case 0:
                effect = "emit-loop-header";
                break;
            case 1:
                effect = "emit-indented-loop-header";
                break;
            case 2:
                effect = "emit-double-indented-loop-header";
                break;
            default:
                error = $"Program statements support at most {SemanticPlanningContext.MaximumDepth} levels of nested blocks.";
                return false;
        }

        var bindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add("variable", itemName)
            .Add("iterable", renderedSource);
        return context.TryEmit(
            effect,
            argumentKind: "loop-header",
            argumentValue: renderedSource,
            bindings,
            depth,
            defined,
            out error);
    }
}
