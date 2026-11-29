using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticPlanningValidation;

namespace Lattice.Core.Generation;

/// <summary>
/// Plans callable and type declarations—classes with constructors, fields, and methods, functions, and
/// return statements—onto language-pack operations.
/// </summary>
internal static class SemanticDeclarationPlanner
{
    internal static bool TryPlanClass(
        ClassRequirement declaredClass,
        int depth,
        HashSet<string> defined,
        SemanticPlanningContext context,
        out string? error)
    {
        error = null;
        if (depth != 0)
        {
            error = "A class declaration is planned only at the top level of a program.";
            return false;
        }

        if (!TryRequireIdentifier(declaredClass.Name, context.Pack, "class name", out error) ||
            !TryRequireIdentifier(declaredClass.InstanceName, context.Pack, "instance name", out error))
        {
            return false;
        }

        if (!context.TryEmit(
                "emit-class-header",
                argumentKind: "class-header",
                argumentValue: declaredClass.Name,
                ImmutableDictionary<string, string>.Empty.WithComparers(StringComparer.Ordinal),
                depth,
                defined,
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
            if (!context.TryEmit(
                    "emit-indented-function-header",
                    argumentKind: "function-header",
                    argumentValue: "__init__",
                    ImmutableDictionary<string, string>.Empty
                        .WithComparers(StringComparer.Ordinal)
                        .Add("function", "__init__")
                        .Add("arguments", initializedFrom),
                    depth: 1,
                    defined,
                    out error))
            {
                return false;
            }

            foreach (var field in declaredClass.Fields)
            {
                if (!TryRequireIdentifier(field.Name, context.Pack, "class field", out error))
                {
                    return false;
                }

                if (!SemanticExpressionRenderer.TryRender(field.InitialValue, context.Pack, out var renderedInitial))
                {
                    error = $"The '{context.Pack.Language}' language pack cannot render the initial value of " +
                        $"'{declaredClass.Name}.{field.Name}'.";
                    return false;
                }

                var fieldBindings = ImmutableDictionary<string, string>.Empty
                    .WithComparers(StringComparer.Ordinal)
                    .Add("instance", declaredClass.InstanceName)
                    .Add("target", field.Name)
                    .Add("expression", renderedInitial);
                if (!context.TryEmit(
                        "emit-double-indented-field-assignment",
                        argumentKind: "field-assignment",
                        argumentValue: field.Name,
                        fieldBindings,
                        depth: 2,
                        defined,
                        out error))
                {
                    return false;
                }
            }
        }

        foreach (var method in declaredClass.Methods)
        {
            if (!TryRequireIdentifier(method.Name, context.Pack, "method name", out error))
            {
                return false;
            }

            var parameterNames = new List<string>(method.Parameters.Length);
            foreach (var parameter in method.Parameters)
            {
                if (!TryRequireIdentifier(parameter.Name, context.Pack, "method parameter", out error))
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
            if (!context.TryEmit(
                    "emit-indented-function-header",
                    argumentKind: "function-header",
                    argumentValue: method.Name,
                    methodBindings,
                    depth: 1,
                    defined,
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

            if (!SemanticRequirementPlanner.TryPlanRequirements(method.Body, depth + 2, bodyDefined, context, out error))
            {
                return false;
            }
        }

        defined.Add(declaredClass.Name);
        return true;
    }

    internal static bool TryPlanFunction(
        FunctionRequirement function,
        int depth,
        HashSet<string> defined,
        SemanticPlanningContext context,
        out string? error)
    {
        error = null;
        if (depth != 0)
        {
            error = "A function declaration is planned only at the top level of a program.";
            return false;
        }

        if (!TryRequireIdentifier(function.Name, context.Pack, "function name", out error))
        {
            return false;
        }

        foreach (var parameter in function.Parameters)
        {
            if (!TryRequireIdentifier(parameter.Name, context.Pack, "function parameter", out error))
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

        if (!context.TryEmit(
                effect,
                argumentKind: "function-header",
                argumentValue: function.Name,
                bindings,
                depth,
                defined,
                out error))
        {
            return false;
        }

        var bodyDefined = new HashSet<string>(defined, StringComparer.Ordinal);
        foreach (var parameter in function.Parameters)
        {
            bodyDefined.Add(parameter.Name);
        }

        if (!SemanticRequirementPlanner.TryPlanRequirements(function.Body, depth + 1, bodyDefined, context, out error) ||
            !context.TryCloseBlock(depth + 1, out error))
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
        SemanticPlanningContext context,
        out string? error)
    {
        error = null;
        if (!TryRequireAvailable(returned.Value, defined, out error))
        {
            return false;
        }

        if (!SemanticExpressionRenderer.TryRender(returned.Value, context.Pack, out var rendered))
        {
            error = $"The '{context.Pack.Language}' language pack cannot render the returned value.";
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

        return context.TryEmit(
            effect,
            argumentKind: "expression",
            argumentValue: rendered,
            ImmutableDictionary<string, string>.Empty.WithComparers(StringComparer.Ordinal),
            depth,
            defined,
            out error);
    }
}
