using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>Validates function declarations and the returns they contain.</summary>
internal static class FunctionRequirementValidator
{
    internal static bool IsValidFunction(
        FunctionRequirement function,
        int depth,
        RequirementContext context)
    {
        if (!ProgramNameRules.IsValidName(function.Name) ||
            function.Parameters.IsDefaultOrEmpty ||
            function.Parameters.Length > SemanticProgramValidator.MaximumParameters ||
            (function.ReturnKind is { } declaredReturn && !ProgramNameRules.IsValidValueKind(declaredReturn)) ||
            function.Body.IsDefaultOrEmpty)
        {
            return false;
        }

        if (!function.Parameters.All(parameter =>
                parameter is not null &&
                ProgramNameRules.IsValidName(parameter.Name) &&
                (parameter.Kind is not { } parameterKind || ProgramNameRules.IsValidValueKind(parameterKind))))
        {
            return false;
        }

        if (function.Parameters
            .Select(parameter => parameter.Name)
            .Distinct(StringComparer.Ordinal)
            .Count() != function.Parameters.Length)
        {
            return false;
        }

        var bodyContext = context with
        {
            Names = function.Parameters
                .Where(parameter => parameter.Kind is not null)
                .ToImmutableDictionary(parameter => parameter.Name, parameter => parameter.Kind!.Value, StringComparer.Ordinal),
            InsideDeclaration = true,
            ReturnKind = function.ReturnKind,
            InsideIteration = false
        };

        return SemanticProgramValidator.AreValid(function.Body, depth + 1, bodyContext);
    }

    /// <summary>
    /// A return is valid inside a declared body; when the declaration states a result kind the returned
    /// value must be compatible with it, and an undeclared kind accepts any value.
    /// </summary>
    internal static bool IsValidReturn(ReturnRequirement requirement, RequirementContext context) =>
        context.InsideDeclaration &&
        SemanticExpressionAnalysis.IsValid(requirement.Value) &&
        (context.ReturnKind is not { } returnKind ||
         SemanticValueKindAnalysis.IsCompatible(
             SemanticValueKindAnalysis.Infer(requirement.Value, context.Names, context.FunctionResults),
             returnKind));

    internal static bool TryCollectFunctions(
        ImmutableArray<ProgramRequirement> requirements,
        out RequirementContext context)
    {
        context = RequirementContext.Empty;
        var functions = ImmutableDictionary.CreateBuilder<string, SemanticProgramValidator.FunctionSignature>(StringComparer.Ordinal);
        var results = ImmutableDictionary.CreateBuilder<string, SemanticValueKind>(StringComparer.Ordinal);

        foreach (var function in requirements.OfType<FunctionRequirement>())
        {
            if (function is null ||
                !ProgramNameRules.IsValidName(function.Name) ||
                function.Parameters.IsDefaultOrEmpty ||
                function.Parameters.Length > SemanticProgramValidator.MaximumParameters ||
                !function.Parameters.All(parameter =>
                    parameter is not null &&
                    (parameter.Kind is not { } parameterKind || ProgramNameRules.IsValidValueKind(parameterKind))) ||
                (function.ReturnKind is { } declaredReturn && !ProgramNameRules.IsValidValueKind(declaredReturn)))
            {
                return false;
            }

            var parameterKinds = function.Parameters
                .Select(parameter => parameter.Kind)
                .ToImmutableArray();
            if (!functions.TryAdd(function.Name, new SemanticProgramValidator.FunctionSignature(parameterKinds, function.ReturnKind)))
            {
                return false;
            }

            if (function.ReturnKind is { } resultKind)
            {
                results[function.Name] = resultKind;
            }
        }

        context = context with
        {
            Functions = functions.ToImmutable(),
            FunctionResults = results.ToImmutable()
        };
        return true;
    }
}
