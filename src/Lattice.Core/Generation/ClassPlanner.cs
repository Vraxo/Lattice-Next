using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>
/// Plans class declarations, their fields, and their methods.
/// </summary>
internal static class ClassPlanner
{
    internal static bool TryPlanClass(
        ClassRequirement declaredClass,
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
            error = "A class declaration is planned only at the top level of a program.";
            return false;
        }

        if (!NameValidator.TryRequireIdentifier(declaredClass.Name, pack, "class name", out error) ||
            !NameValidator.TryRequireIdentifier(declaredClass.InstanceName, pack, "instance name", out error))
        {
            return false;
        }

        if (!StatementEmitter.TryEmit(
                pack,
                pipeline,
                "emit-class-header",
                argumentKind: "class-header",
                argumentValue: declaredClass.Name,
                ImmutableDictionary<string, string>.Empty.WithComparers(StringComparer.Ordinal),
                depth,
                defined,
                planned,
                out error))
        {
            return false;
        }

        if (!declaredClass.Fields.IsDefaultOrEmpty)
        {
            // The constructor receives whatever the fields start from, in field order, so a field that
            // starts at a request-declared value is initialized from the argument of that name.
            var initializedFrom = string.Join(
                ", ",
                declaredClass.Fields
                    .SelectMany(field => SemanticExpressionAnalysis.GetReferencedNames(field.InitialValue))
                    .Where(name => !string.Equals(name, declaredClass.InstanceName, StringComparison.Ordinal))
                    .Distinct(StringComparer.Ordinal)
                    .Prepend(declaredClass.InstanceName));
            if (!StatementEmitter.TryEmit(
                    pack,
                    pipeline,
                    "emit-indented-function-header",
                    argumentKind: "function-header",
                    argumentValue: "__init__",
                    ImmutableDictionary<string, string>.Empty
                        .WithComparers(StringComparer.Ordinal)
                        .Add("function", "__init__")
                        .Add("arguments", initializedFrom),
                    depth: 1,
                    defined,
                    planned,
                    out error))
            {
                return false;
            }

            foreach (var field in declaredClass.Fields)
            {
                if (!NameValidator.TryRequireIdentifier(field.Name, pack, "class field", out error))
                {
                    return false;
                }

                if (!SemanticExpressionRenderer.TryRender(field.InitialValue, pack, out var renderedInitial))
                {
                    error = $"The '{pack.Language}' language pack cannot render the initial value of " +
                        $"'{declaredClass.Name}.{field.Name}'.";
                    return false;
                }

                var fieldBindings = ImmutableDictionary<string, string>.Empty
                    .WithComparers(StringComparer.Ordinal)
                    .Add("instance", declaredClass.InstanceName)
                    .Add("target", field.Name)
                    .Add("expression", renderedInitial);
                if (!StatementEmitter.TryEmit(
                        pack,
                        pipeline,
                        "emit-double-indented-field-assignment",
                        argumentKind: "field-assignment",
                        argumentValue: field.Name,
                        fieldBindings,
                        depth: 2,
                        defined,
                        planned,
                        out error))
                {
                    return false;
                }
            }
        }

        foreach (var method in declaredClass.Methods)
        {
            if (!NameValidator.TryRequireIdentifier(method.Name, pack, "method name", out error))
            {
                return false;
            }

            var parameterNames = new List<string>(method.Parameters.Length);
            foreach (var parameter in method.Parameters)
            {
                if (!NameValidator.TryRequireIdentifier(parameter.Name, pack, "method parameter", out error))
                {
                    return false;
                }

                parameterNames.Add(parameter.Name);
            }

            var arguments = string.Join(
                ", ",
                parameterNames.Prepend(declaredClass.InstanceName));
            var methodBindings = ImmutableDictionary<string, string>.Empty
                .WithComparers(StringComparer.Ordinal)
                .Add("function", method.Name)
                .Add("arguments", arguments);
            if (!StatementEmitter.TryEmit(
                    pack,
                    pipeline,
                    "emit-indented-function-header",
                    argumentKind: "function-header",
                    argumentValue: method.Name,
                    methodBindings,
                    depth: 1,
                    defined,
                    planned,
                    out error))
            {
                return false;
            }

            var bodyDefined = new HashSet<string>(defined, StringComparer.Ordinal)
            {
                declaredClass.InstanceName
            };
            foreach (var name in parameterNames)
            {
                bodyDefined.Add(name);
            }

            if (!RequirementPlanner.TryPlanRequirements(method.Body, depth + 2, bodyDefined, pack, pipeline, planned, out error))
            {
                return false;
            }
        }

        defined.Add(declaredClass.Name);
        return true;
    }
}
