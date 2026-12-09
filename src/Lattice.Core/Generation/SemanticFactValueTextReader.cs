using System.Collections.Immutable;
using System.Globalization;
using static Lattice.Core.Generation.SemanticFactValueReader;

namespace Lattice.Core.Generation;

/// <summary>
/// Reads one request value: a name the method receives, a field of the declaring class, a boolean,
/// a number, or a quoted text.
/// </summary>
internal static class SemanticFactValueTextReader
{
    internal const string GuardValueId = "value";
    internal const string ClassFieldInitialValueId = "initial";

    internal static bool TryReadOperand(
        string text,
        ImmutableArray<FunctionParameter> parameters,
        ImmutableArray<ClassField> fields,
        string instanceName,
        out SemanticExpression expression)
    {
        expression = null!;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        if (parameters.Any(parameter => string.Equals(parameter.Name, text, StringComparison.Ordinal)))
        {
            expression = new SemanticNameExpression(text);
            return true;
        }

        if (fields.Any(field => string.Equals(field.Name, text, StringComparison.Ordinal)))
        {
            expression = new SemanticMemberAccessExpression(new SemanticNameExpression(instanceName), text);
            return true;
        }

        if (bool.TryParse(text, out var boolean))
        {
            expression = new SemanticBooleanExpression(boolean);
            return true;
        }

        var number = new SemanticNumberExpression(text);
        if (SemanticExpressionAnalysis.IsValid(number))
        {
            expression = number;
            return true;
        }

        if (text.Length > 1 && text[0] == '"' && text[^1] == '"')
        {
            var quoted = new SemanticTextExpression(text[1..^1]);
            if (SemanticExpressionAnalysis.IsValid(quoted))
            {
                expression = quoted;
                return true;
            }
        }

        return false;
    }

    internal static bool TryReadInitialValue(string text, out SemanticExpression expression)
    {
        expression = null!;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        if (bool.TryParse(text, out var boolean))
        {
            expression = new SemanticBooleanExpression(boolean);
            return true;
        }

        var number = new SemanticNumberExpression(text);
        if (SemanticExpressionAnalysis.IsValid(number))
        {
            expression = number;
            return true;
        }

        if (text.Length > 1 && text[0] == '"' && text[^1] == '"')
        {
            var quoted = new SemanticTextExpression(text[1..^1]);
            if (SemanticExpressionAnalysis.IsValid(quoted))
            {
                expression = quoted;
                return true;
            }
        }

        if (IsIdentifierCharacters(text))
        {
            expression = new SemanticNameExpression(text);
            return true;
        }

        return false;
    }

    private static bool IsIdentifierCharacters(string value) =>
        (char.IsLetter(value[0]) || value[0] == '_') &&
        value.All(character => char.IsLetterOrDigit(character) || character == '_');
}
