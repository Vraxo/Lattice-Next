using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticPlanningValidation;

namespace Lattice.Core.Generation;

/// <summary>
/// Plans atomic imperative statements onto language-pack operations: assignments, element and
/// augmented updates, standard outputs, and module imports.
/// </summary>
internal static class SemanticStatementPlanner
{
    internal static bool TryPlanAssignment(
        AssignmentRequirement assignment,
        int depth,
        HashSet<string> defined,
        SemanticPlanningContext context,
        out string? error)
    {
        error = null;
        if (!TryRequireAvailable(assignment.Value, defined, out error))
        {
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(assignment.Value, context.Pack, out var rendered))
        {
            error = $"The '{context.Pack.Language}' language pack cannot render the value assigned to " +
                $"'{assignment.VariableName}'.";
            return false;
        }

        if (!TryEmitAssignment(
                assignment.VariableName,
                rendered,
                depth,
                defined,
                context,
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
        SemanticPlanningContext context,
        out string? error)
    {
        error = null;
        if (!TryRequireAvailable(element.Target, defined, out error) ||
            !TryRequireAvailable(element.Value, defined, out error))
        {
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(element.Target, context.Pack, out var renderedTarget) ||
            !SemanticExpressionRenderer.TryRender(element.Value, context.Pack, out var renderedValue))
        {
            error = "The language pack cannot render the requested element update.";
            return false;
        }

        return TryEmitAssignment(
            renderedTarget,
            renderedValue,
            depth,
            defined,
            context,
            out error,
            targetIsIdentifier: false);
    }

    internal static bool TryEmitAssignment(
        string variableName,
        string renderedValue,
        int depth,
        IReadOnlySet<string> defined,
        SemanticPlanningContext context,
        out string? error,
        bool targetIsIdentifier = true)
    {
        error = null;
        if (targetIsIdentifier &&
            !TryRequireIdentifier(variableName, context.Pack, "assignment target", out error))
        {
            return false;
        }

        string effect;
        switch (depth)
        {
            case 0:
                effect = "emit-assignment";
                break;
            case 1:
                effect = "emit-indented-assignment";
                break;
            case 2:
                effect = "emit-double-indented-assignment";
                break;
            case 3:
                effect = "emit-triple-indented-assignment";
                break;
            default:
                error = $"Program statements support at most {SemanticPlanningContext.MaximumDepth} levels of nested blocks.";
                return false;
        }

        var bindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add("target", variableName)
            .Add("expression", renderedValue);
        return context.TryEmit(
            effect,
            argumentKind: "assignment",
            argumentValue: variableName,
            bindings,
            depth,
            defined,
            out error);
    }

    /// <summary>
    /// Plans an in-place update: the pack supplies the compound operator symbol, so no target-language
    /// punctuation is decided here.
    /// </summary>
    internal static bool TryPlanAugmentedAssignment(
        AugmentedAssignmentRequirement update,
        int depth,
        HashSet<string> defined,
        SemanticPlanningContext context,
        out string? error)
    {
        error = null;
        if (!TryRequireAvailable(update.Target, defined, out error) ||
            !TryRequireAvailable(update.Value, defined, out error))
        {
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(update.Target, context.Pack, out var renderedTarget) ||
            !SemanticExpressionRenderer.TryRender(update.Value, context.Pack, out var renderedValue) ||
            !SemanticExpressionRenderer.TryRenderOperator(update.Operator, context.Pack, out var renderedOperator))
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
                error = $"Program statements support at most {SemanticPlanningContext.MaximumDepth} levels of nested blocks.";
                return false;
        }

        var bindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add("target", renderedTarget)
            .Add("operator", renderedOperator)
            .Add("expression", renderedValue);
        return context.TryEmit(
            effect,
            argumentKind: "augmented-assignment",
            argumentValue: renderedTarget,
            bindings,
            depth,
            defined,
            out error);
    }

    internal static bool TryPlanOutput(
        OutputRequirement output,
        int depth,
        HashSet<string> defined,
        SemanticPlanningContext context,
        out string? error)
    {
        error = null;
        if (!TryRequireAvailable(output.Value, defined, out error))
        {
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(output.Value, context.Pack, out var rendered))
        {
            error = $"The '{context.Pack.Language}' language pack cannot render a requested output value.";
            return false;
        }

        string effect;
        switch (depth)
        {
            case 0:
                effect = "write-standard-output";
                break;
            case 1:
                effect = "write-standard-output-indented-expression";
                break;
            case 2:
                effect = "write-standard-output-double-indented-expression";
                break;
            case 3:
                effect = "write-standard-output-triple-indented-expression";
                break;
            default:
                error = $"Program statements support at most {SemanticPlanningContext.MaximumDepth} levels of nested blocks.";
                return false;
        }

        return context.TryEmit(
            effect,
            argumentKind: "expression",
            argumentValue: rendered,
            ImmutableDictionary<string, string>.Empty.WithComparers(StringComparer.Ordinal),
            depth,
            defined,
            out error);
    }

    /// <summary>
    /// Plans one import: the pack spells how a module is made available, so no language syntax is
    /// decided here.
    /// </summary>
    internal static bool TryPlanImport(
        ImportRequirement import,
        int depth,
        IReadOnlySet<string> defined,
        SemanticPlanningContext context,
        out string? error)
    {
        error = null;
        if (depth != 0)
        {
            error = "An import is planned at the top level of a program.";
            return false;
        }

        var bindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add("module", import.Module);
        return context.TryEmit(
            effect: "emit-import",
            argumentKind: "module-name",
            argumentValue: import.Module,
            bindings,
            depth,
            defined,
            out error);
    }
}
