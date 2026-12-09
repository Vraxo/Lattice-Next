namespace Lattice.Core.Generation;

/// <summary>Finds the spelling the pack gives one semantic operator and returns its token.</summary>
internal static class OperatorTokenizer
{
    /// <summary>Returns the operator format the pack declares for this operator, or false when it names none.</summary>
    internal static bool TryFindFormat(
        GenerationInputSyntax syntax,
        SemanticExpressionOperator expressionOperator,
        out GenerationInputExpressionOperatorFormat format)
    {
        var kind = SemanticOperatorVocabulary.GetOperatorKind(expressionOperator);
        format = syntax.ExpressionOperators.FirstOrDefault(candidate => candidate.Kind == kind)!;
        return format is not null;
    }
}
