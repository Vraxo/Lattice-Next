using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticFactValueReader;

namespace Lattice.Core.Generation;

internal static class FunctionConversionRequirementReader
{
    /// <summary>
    /// Builds the attempted conversion a declaration performs and the recovery it describes: the body
    /// converts the declared parameter and the handler returns the captured fallback message.
    /// </summary>
    internal static bool TryBuildConversion(
        SequenceSemanticFact fact,
        string parameterName,
        out ProgramRequirement? requirement,
        out string? error)
    {
        requirement = null;
        error = null;
        if (!fact.Values.TryGetValue(FunctionFactIds.ConversionTargetValueId, out var targetText) ||
            !Enum.TryParse<SemanticValueKind>(targetText, ignoreCase: false, out var target) ||
            target is not (SemanticValueKind.Number or SemanticValueKind.Text) ||
            !fact.Values.TryGetValue(FunctionFactIds.ConversionErrorValueId, out var errorType) ||
            string.IsNullOrWhiteSpace(errorType) ||
            !fact.Values.TryGetValue(FunctionFactIds.ConversionFallbackValueId, out var fallback))
        {
            error = "A generic conversion requires a target kind, a handled error type, and a fallback message.";
            return false;
        }

        requirement = new TryRequirement(
            [
                new ReturnRequirement(new SemanticConversionExpression(
                    target,
                    new SemanticNameExpression(parameterName)))
            ],
            [
                new HandlerRequirement(
                    errorType,
                    [new ReturnRequirement(new SemanticTextExpression(fallback))])
            ],
            ResultName: null);
        return true;
    }
}
