namespace Lattice.Core.Generation;

/// <summary>
/// Reads one comparison operator from either the pack's declared infix tokens or the model's own comparison
/// vocabulary.
/// </summary>
internal static class ComparisonOperatorSyntaxReader
{
    internal static bool TryRead(
        string source,
        GenerationInputSyntax syntax,
        out SemanticExpressionOperator expressionOperator)
    {
        expressionOperator = default;
        if (string.IsNullOrWhiteSpace(source))
        {
            return false;
        }

        var matchingToken = syntax.ExpressionOperators.FirstOrDefault(format =>
            format.Fixity == "infix" &&
            format.Token.Equals(source.Trim(), StringComparison.Ordinal));
        if (matchingToken is not null &&
            SemanticOperatorVocabulary.TryMapOperatorKind(matchingToken.Kind, out expressionOperator) &&
            SemanticOperatorVocabulary.IsComparisonOperator(expressionOperator))
        {
            return true;
        }

        return ComparisonOperatorNormalizer.TryParse(source, out expressionOperator);
    }
}
