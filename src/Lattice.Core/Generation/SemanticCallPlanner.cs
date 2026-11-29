using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticPlanningValidation;

namespace Lattice.Core.Generation;

/// <summary>
/// Plans free function calls, instance method calls, and contract-backed API invocations onto
/// language-pack operations.
/// </summary>
internal static class SemanticCallPlanner
{
    internal static bool TryPlanCall(
        CallRequirement call,
        int depth,
        HashSet<string> defined,
        SemanticPlanningContext context,
        out string? error)
    {
        error = null;
        if (call.ApiContract is { } expressionContract &&
            context.Pack.ApiExpressionFormats.Any(format => format.Contract == expressionContract))
        {
            if (call.Receiver is not null || depth > 3 ||
                !TryRequireAvailable(new SemanticApiExpression(expressionContract) { Arguments = call.Arguments }, defined, out error))
            {
                error ??= "A contract call declares its receiver as an argument and needs a supported statement depth.";
                return false;
            }

            if (!SemanticExpressionRenderer.TryRender(
                    new SemanticApiExpression(expressionContract) { Arguments = call.Arguments }, context.Pack, out var expression))
            {
                error = $"The '{context.Pack.Language}' language pack cannot render API contract '{expressionContract}' with these arguments.";
                return false;
            }

            var expressionEffect = depth switch
            {
                0 => "emit-expression-statement",
                1 => "emit-indented-expression-statement",
                2 => "emit-double-indented-expression-statement",
                _ => "emit-triple-indented-expression-statement"
            };
            return context.TryEmit(expressionEffect, "expression", expression,
                ImmutableDictionary<string, string>.Empty.WithComparers(StringComparer.Ordinal).Add("expression", expression),
                depth, defined, out error);
        }

        if (!TryRequireIdentifier(call.FunctionName, context.Pack, "called function", out error))
        {
            return false;
        }

        string callee;
        if (call.Receiver is { } receiver)
        {
            if (!TryRequireIdentifier(receiver, context.Pack, "call receiver", out error))
            {
                return false;
            }

            if (context.Pack.InputSyntax?.MemberAccessFormat is not { } memberAccessFormat)
            {
                error = $"The '{context.Pack.Language}' language pack cannot render a method call.";
                return false;
            }

            if (!defined.Contains(receiver))
            {
                error = $"The program uses the value '{receiver}' before any requirement defines it.";
                return false;
            }

            callee = receiver + memberAccessFormat.Separator + call.FunctionName;
        }
        else
        {
            callee = call.FunctionName;
        }

        var arguments = new List<string>(call.Arguments.Length);
        foreach (var argument in call.Arguments)
        {
            if (!TryRequireAvailable(argument, defined, out error))
            {
                return false;
            }

            if (!SemanticExpressionRenderer.TryRender(argument, context.Pack, out var renderedArgument))
            {
                error = $"The '{context.Pack.Language}' language pack cannot render an argument of '{call.FunctionName}'.";
                return false;
            }

            arguments.Add(renderedArgument);
        }

        string effect;
        var prefix = depth switch
        {
            0 => string.Empty,
            1 => "indented-",
            2 => "double-indented-",
            _ => null
        };
        if (prefix is null)
        {
            error = $"Program statements support at most {SemanticPlanningContext.MaximumDepth} levels of nested blocks.";
            return false;
        }

        var bindings = ImmutableDictionary<string, string>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add("function", callee);
        string family;
        if (call.ApiContract is { } apiContract)
        {
            if (!TryRequireContract(apiContract, out error))
            {
                return false;
            }

            family = "api-call";
        }
        else
        {
            family = arguments.Count == 0 ? "nullary-call" : "call";
        }

        effect = $"emit-{prefix}{family}";
        if (arguments.Count > 0)
        {
            bindings = bindings.Add("arguments", string.Join(", ", arguments));
        }

        return context.TryEmit(
            effect,
            argumentKind: "call",
            argumentValue: callee,
            bindings,
            depth,
            defined,
            out error,
            call.ApiContract is { } contract
                ? ImmutableArray.Create($"api:{contract}")
                : ImmutableArray<string>.Empty);
    }
}
