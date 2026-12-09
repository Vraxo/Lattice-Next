using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>Precedence-climbing parser for one tokenized expression.</summary>
internal sealed class SemanticExpressionSyntaxParser(
    ImmutableArray<Token> tokens,
    GenerationInputSyntax syntax)
{
    private int position;

    internal bool TryParse(out SemanticExpression? expression)
    {
        expression = null;
        return TryParseExpression(0, out expression) &&
            Current.Kind == TokenKind.End;
    }

    internal bool TryParseArgumentValues(out ImmutableArray<SemanticExpression> values)
    {
        values = [];
        return Current.Kind == TokenKind.OpenDelimiter &&
            Current.Value == syntax.FunctionCallFormat.OpeningDelimiter &&
            TryParseValues(syntax.FunctionCallFormat.ClosingDelimiter, out values) && Current.Kind == TokenKind.End;
    }

    private Token Current => tokens[position];

    private bool TryParseExpression(int minimumPrecedence, out SemanticExpression? expression)
    {
        expression = null;
        if (!TryParsePrefixOrPrimary(out var left))
        {
            return false;
        }

        while (Current.Kind == TokenKind.Operator &&
               TryGetOperator(Current, "infix", out var format) &&
               format.Precedence >= minimumPrecedence)
        {
            position++;
            if (!TryParseExpression(format.Precedence + 1, out var right) ||
                !SemanticOperatorVocabulary.TryMapOperatorKind(format.Kind, out var expressionOperator))
            {
                return false;
            }

            left = new SemanticBinaryExpression(expressionOperator, left!, right!);
        }

        expression = left;
        return true;
    }

    private bool TryParsePrefixOrPrimary(out SemanticExpression? expression)
    {
        if (!TryParsePrimary(out expression))
        {
            return false;
        }

        while (true)
        {
            if (Current.Kind == TokenKind.MemberSeparator)
            {
                position++;
                if (Current.Kind != TokenKind.Identifier)
                {
                    return false;
                }

                expression = new SemanticMemberAccessExpression(expression!, Current.Value);
                position++;
            }
            else if (Current.Kind == TokenKind.OpenDelimiter &&
                     Current.Value == syntax.FunctionCallFormat.OpeningDelimiter)
            {
                if (!TryParseValues(syntax.FunctionCallFormat.ClosingDelimiter, out var arguments))
                {
                    return false;
                }

                if (expression is SemanticNameExpression apiName &&
                    apiName.Name == syntax.ApiReferenceFunctionName)
                {
                    if (arguments.IsDefaultOrEmpty || arguments[0] is not SemanticTextExpression contract)
                    {
                        return false;
                    }

                    expression = new SemanticApiExpression(contract.Value)
                    {
                        Arguments = arguments.RemoveAt(0)
                    };
                    continue;
                }

                expression = expression switch
                {
                    SemanticNameExpression name => new SemanticFunctionCallExpression(name.Name, arguments),
                    SemanticMemberAccessExpression member => new SemanticMethodCallExpression(member.Target, member.Member, arguments),
                    _ => null
                };
                if (expression is null)
                {
                    return false;
                }
            }
            else if (Current.Kind == TokenKind.OpenDelimiter && syntax.SubscriptDelimiter is { } subscript &&
                     Current.Value == subscript.OpeningDelimiter)
            {
                position++;
                if (!TryParseExpression(0, out var key) || Current.Kind != TokenKind.CloseDelimiter ||
                    Current.Value != subscript.ClosingDelimiter)
                {
                    return false;
                }

                position++;
                expression = new SemanticSubscriptExpression(expression!, key!);
            }
            else
            {
                return true;
            }
        }
    }

    private bool TryParsePrimary(out SemanticExpression? expression)
    {
        expression = null;
        if (Current.Kind == TokenKind.Operator && TryGetOperator(Current, "prefix", out var prefix))
        {
            position++;
            if (!SemanticOperatorVocabulary.TryMapOperatorKind(prefix.Kind, out var prefixOperator) ||
                !TryParseExpression(prefix.Precedence, out var operand))
            {
                return false;
            }

            expression = new SemanticUnaryExpression(prefixOperator, operand!);
            return true;
        }

        if (Current.Kind == TokenKind.OpenDelimiter && syntax.ListLiteralDelimiter is { } list &&
            Current.Value == list.OpeningDelimiter)
        {
            if (!TryParseValues(list.ClosingDelimiter, out var items))
            {
                return false;
            }

            expression = new SemanticListLiteralExpression(items);
            return true;
        }

        if (Current.Kind == TokenKind.OpenDelimiter)
        {
            if (Current.Value != syntax.ExpressionGroupingDelimiter?.OpeningDelimiter)
            {
                return false;
            }

            var closingDelimiter = Current.MatchingDelimiter;
            position++;
            if (closingDelimiter is null ||
                !TryParseExpression(0, out var grouped) ||
                Current.Kind != TokenKind.CloseDelimiter ||
                Current.Value != closingDelimiter)
            {
                return false;
            }

            position++;
            expression = grouped;
            return true;
        }

        if (Current.Kind == TokenKind.Number)
        {
            if (!InputSyntaxNumberSyntax.TryNormalizeNumberLiteral(
                    Current.Value, syntax.NumberLiteralFormat, out var canonicalNumber))
            {
                return false;
            }

            expression = new SemanticNumberExpression(canonicalNumber);
            position++;
            return true;
        }

        if (Current.Kind == TokenKind.Text)
        {
            expression = new SemanticTextExpression(Current.Value);
            position++;
            return true;
        }

        if (Current.Kind != TokenKind.Identifier)
        {
            return false;
        }

        if (syntax.BooleanLiteralFormat is { } booleanFormat)
        {
            if (Current.Value == booleanFormat.TrueLiteral)
            {
                expression = new SemanticBooleanExpression(true);
                position++;
                return true;
            }

            if (Current.Value == booleanFormat.FalseLiteral)
            {
                expression = new SemanticBooleanExpression(false);
                position++;
                return true;
            }
        }

        expression = new SemanticNameExpression(Current.Value);
        position++;
        return true;
    }

    private bool TryParseValues(string closingDelimiter, out ImmutableArray<SemanticExpression> values)
    {
        values = [];
        position++;
        var arguments = ImmutableArray.CreateBuilder<SemanticExpression>();
        if (Current.Kind == TokenKind.CloseDelimiter &&
            Current.Value == closingDelimiter)
        {
            position++;
            return true;
        }

        while (true)
        {
            if (!TryParseExpression(0, out var argument))
            {
                return false;
            }

            arguments.Add(argument!);
            if (Current.Kind == TokenKind.ArgumentSeparator)
            {
                position++;
                continue;
            }

            if (Current.Kind != TokenKind.CloseDelimiter ||
                Current.Value != closingDelimiter)
            {
                return false;
            }

            position++;
            values = arguments.ToImmutable();
            return true;
        }
    }

    private bool TryGetOperator(
        Token token,
        string fixity,
        out GenerationInputExpressionOperatorFormat format)
    {
        format = syntax.ExpressionOperators.FirstOrDefault(candidate =>
            candidate.Token == token.Value && candidate.Fixity == fixity)!;
        return format is not null;
    }
}
