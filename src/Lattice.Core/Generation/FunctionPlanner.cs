using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>
/// Plans function declarations and return requirements.
/// </summary>
internal static class FunctionPlanner
{
    internal static bool TryPlanFunction(
        FunctionRequirement function,
        int depth,
        HashSet<string> defined,
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
    {
        error = null;
        if (depth != 0)
        {
            error = "A function declaration is planned only at the top level of a program.";
            return false;
        }

        if (!NameValidator.TryRequireIdentifier(function.Name, pack, "function name", out error))
        {
            return false;
        }

        foreach (var parameter in function.Parameters)
        {
            if (!NameValidator.TryRequireIdentifier(parameter.Name, pack, "function parameter", out error))
            {
                return false;
            }
        }

        var parameters = string.Join(
            ", ",
            function.Parameters.Select(parameter => parameter.Name));
        var bindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add("function", function.Name);
        string effect;
        if (parameters.Length == 0)
        {
            effect = "emit-nullary-function-header";
        }
        else
        {
            effect = "emit-function-header";
            bindings = bindings.Add("arguments", parameters);
        }

        if (!StatementEmitter.TryEmit(
                pack,
                pipeline,
                effect,
                argumentKind: "function-header",
                argumentValue: function.Name,
                bindings,
                depth,
                defined,
                planned,
                out error))
        {
            return false;
        }

        var bodyDefined = new HashSet<string>(defined, StringComparer.Ordinal);
        foreach (var parameter in function.Parameters)
        {
            bodyDefined.Add(parameter.Name);
        }

        if (!RequirementPlanner.TryPlanRequirements(function.Body, depth + 1, bodyDefined, pack, pipeline, planned, out error) ||
            !StatementEmitter.TryCloseBlock(depth + 1, pack, pipeline, planned, out error))
        {
            return false;
        }

        defined.Add(function.Name);
        return true;
    }

    internal static bool TryPlanReturn(
        ReturnRequirement returned,
        int depth,
        HashSet<string> defined,
        GenerationLanguagePack pack,
        SequenceGenerationPipeline pipeline,
        ImmutableArray<PlannedProgramStatement>.Builder planned,
        out string? error)
    {
        error = null;
        if (!ExpressionAvailabilityValidator.TryRequireAvailable(returned.Value, defined, out error))
        {
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(returned.Value, pack, out var rendered))
        {
            error = $"The '{pack.Language}' language pack cannot render the returned value.";
            return false;
        }

        string effect;
        switch (depth)
        {
            case 1:
                effect = "return-value-indented-expression";
                break;
            case 2:
                effect = "return-value-double-indented-expression";
                break;
            case 3:
                effect = "return-value-triple-indented-expression";
                break;
            default:
                error = "A return is planned inside a function or method body, one to three levels deep.";
                return false;
        }

        return StatementEmitter.TryEmit(
            pack,
            pipeline,
            effect,
            argumentKind: "expression",
            argumentValue: rendered,
            ImmutableDictionary<string, string>.Empty.WithComparers(StringComparer.Ordinal),
            depth,
            defined,
            planned,
            out error);
    }
}
