using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>Validates declared classes: their identity, fields, and method bodies.</summary>
internal static class ClassRequirementValidator
{
    internal static bool IsValidClass(
        ClassRequirement declaredClass,
        int depth,
        RequirementContext context)
    {
        if (!ProgramNameRules.IsValidName(declaredClass.Name) ||
            !ProgramNameRules.IsValidName(declaredClass.InstanceName) ||
            declaredClass.Fields.IsDefault ||
            declaredClass.Fields.Length > SemanticProgramValidator.MaximumParameters ||
            declaredClass.Methods.IsDefault ||
            declaredClass.Methods.Length > SemanticProgramValidator.MaximumParameters ||
            (declaredClass.Fields.IsDefaultOrEmpty && declaredClass.Methods.IsDefaultOrEmpty))
        {
            return false;
        }

        if (!declaredClass.Fields.All(field =>
                field is not null &&
                ProgramNameRules.IsValidName(field.Name) &&
                SemanticExpressionAnalysis.IsValid(field.InitialValue)) ||
            declaredClass.Fields
                .Select(field => field.Name)
                .Distinct(StringComparer.Ordinal)
                .Count() != declaredClass.Fields.Length)
        {
            return false;
        }

        if (!declaredClass.Methods.All(method => IsValidMethod(method, depth, context)))
        {
            return false;
        }

        return declaredClass.Methods
            .Select(method => method.Name)
            .Distinct(StringComparer.Ordinal)
            .Count() == declaredClass.Methods.Length;
    }

    internal static bool IsValidMethod(
        MethodRequirement method,
        int depth,
        RequirementContext context)
    {
        if (method is null ||
            !ProgramNameRules.IsValidName(method.Name) ||
            method.Parameters.IsDefault ||
            method.Parameters.Length > SemanticProgramValidator.MaximumParameters ||
            (method.ReturnKind is { } returnKind && !ProgramNameRules.IsValidValueKind(returnKind)) ||
            method.Body.IsDefaultOrEmpty)
        {
            return false;
        }

        if (!method.Parameters.All(parameter =>
                parameter is not null &&
                ProgramNameRules.IsValidName(parameter.Name) &&
                (parameter.Kind is not { } parameterKind || ProgramNameRules.IsValidValueKind(parameterKind))))
        {
            return false;
        }

        if (method.Parameters
            .Select(parameter => parameter.Name)
            .Distinct(StringComparer.Ordinal)
            .Count() != method.Parameters.Length)
        {
            return false;
        }

        var bodyContext = context with
        {
            Names = method.Parameters
                .Where(parameter => parameter.Kind is not null)
                .ToImmutableDictionary(parameter => parameter.Name, parameter => parameter.Kind!.Value, StringComparer.Ordinal),
            InsideDeclaration = true,
            ReturnKind = method.ReturnKind,
            InsideIteration = false
        };

        return SemanticProgramValidator.AreValid(method.Body, depth + 1, bodyContext);
    }
}
