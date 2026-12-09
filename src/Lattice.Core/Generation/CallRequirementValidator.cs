using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>Validates call requirements, declared-call checks, and signature matching.</summary>
internal static class CallRequirementValidator
{
    internal static bool IsValidDeclaredCall(SemanticExpression value, RequirementContext context) =>
        value is not SemanticFunctionCallExpression call ||
        !context.Functions.TryGetValue(call.Name, out var signature) ||
        MatchesSignature(call, signature, context);

    /// <summary>Returns true when a call supplies one compatible argument per declared parameter.</summary>
    internal static bool MatchesSignature(
        SemanticFunctionCallExpression call,
        SemanticProgramValidator.FunctionSignature signature,
        RequirementContext context)
    {
        if (signature.ParameterKinds.Length != call.Arguments.Length)
        {
            return false;
        }

        for (var index = 0; index < call.Arguments.Length; index++)
        {
            if (signature.ParameterKinds[index] is not { } parameterKind)
            {
                continue;
            }

            var inferred = SemanticValueKindAnalysis.Infer(
                call.Arguments[index],
                context.Names,
                context.FunctionResults);
            if (!SemanticValueKindAnalysis.IsCompatible(inferred, parameterKind))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// An API contract id is the knowledge's own spelling: letters, digits, and hyphens, never a language's.
    /// </summary>
    private static bool IsValidApiContract(string contract) =>
        !string.IsNullOrWhiteSpace(contract) &&
        contract.Length <= 128 &&
        contract.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

    internal static bool IsValidCall(CallRequirement call, RequirementContext context)
    {
        if (!ProgramNameRules.IsValidName(call.FunctionName) ||
            (call.Receiver is not null && !ProgramNameRules.IsValidName(call.Receiver)) ||
            (call.ApiContract is not null && !IsValidApiContract(call.ApiContract)) ||
            call.Arguments.IsDefault ||
            call.Arguments.Length > SemanticProgramValidator.MaximumParameters ||
            !call.Arguments.All(argument => SemanticExpressionAnalysis.IsValid(argument)))
        {
            return false;
        }

        if (call.Receiver is not null)
        {
            return true;
        }

        if (!context.Functions.TryGetValue(call.FunctionName, out var signature))
        {
            return true;
        }

        return MatchesSignature(
            new SemanticFunctionCallExpression(call.FunctionName, call.Arguments),
            signature,
            context);
    }
}
