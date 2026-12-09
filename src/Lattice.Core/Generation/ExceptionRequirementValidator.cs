using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>Validates raise requirements and try/handler blocks.</summary>
internal static class ExceptionRequirementValidator
{
    internal static bool IsValidRaise(RaiseRequirement requirement, RequirementContext context)
    {
        if (!ProgramNameRules.IsValidName(requirement.ErrorType))
        {
            return false;
        }

        if (requirement.Condition is null)
        {
            return true;
        }

        return SemanticExpressionAnalysis.IsValid(requirement.Condition) &&
            SemanticValueKindAnalysis.IsCompatible(
                SemanticValueKindAnalysis.Infer(
                    requirement.Condition,
                    context.Names,
                    context.FunctionResults),
                SemanticValueKind.Boolean);
    }

    internal static bool IsValidTry(
        TryRequirement attempt,
        int depth,
        RequirementContext context)
    {
        if (attempt.Body.IsDefaultOrEmpty ||
            attempt.Handlers.IsDefaultOrEmpty ||
            attempt.Handlers.Length > SemanticProgramValidator.MaximumParameters ||
            (attempt.ResultName is not null && !ProgramNameRules.IsValidName(attempt.ResultName)))
        {
            return false;
        }

        if (!attempt.Handlers.All(handler =>
                handler is not null &&
                ProgramNameRules.IsValidQualifiedName(handler.ErrorType) &&
                !handler.Body.IsDefaultOrEmpty &&
                SemanticProgramValidator.AreValid(handler.Body, depth + 1, context)))
        {
            return false;
        }

        if (attempt.Handlers
            .Select(handler => handler.ErrorType)
            .Distinct(StringComparer.Ordinal)
            .Count() != attempt.Handlers.Length)
        {
            return false;
        }

        return SemanticProgramValidator.AreValid(attempt.Body, depth + 1, context);
    }
}
