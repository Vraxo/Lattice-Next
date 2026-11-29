using System.Collections.Immutable;

namespace Lattice.Core.Generation;

internal static class SemanticExpressionValidator
{
    private const int MaximumDepth = 64;
    private const int MaximumNodes = 2048;
    private const int MaximumValueLength = 16_384;

    public static bool IsValid(SemanticExpression? expression)
    {
        var nodeCount = 0;
        return IsValid(expression, depth: 0, ref nodeCount);
    }

    private static bool IsValid(SemanticExpression? expression, int depth, ref int nodeCount)
    {
        nodeCount++;
        if (expression is null || depth > MaximumDepth || nodeCount > MaximumNodes)
        {
            return false;
        }

        return expression switch
        {
            SemanticNameExpression name => IsValidIdentifier(name.Name),
            SemanticNumberExpression number => IsValidCanonicalNumber(number.Value),
            SemanticTextExpression text => text.Value is not null && text.Value.Length <= MaximumValueLength,
            SemanticBooleanExpression => true,
            SemanticUnaryExpression unary =>
                Enum.IsDefined(unary.Operator) && IsValid(unary.Operand, depth + 1, ref nodeCount),
            SemanticBinaryExpression binary =>
                Enum.IsDefined(binary.Operator) &&
                IsValid(binary.Left, depth + 1, ref nodeCount) &&
                IsValid(binary.Right, depth + 1, ref nodeCount),
            SemanticFunctionCallExpression call => IsValidCallArguments(call, depth, ref nodeCount),
            SemanticMemberAccessExpression member =>
                IsValidIdentifier(member.Member) && IsValid(member.Target, depth + 1, ref nodeCount),
            SemanticProgramArgumentExpression programArgument =>
                programArgument.Position is >= 0 and <= 63,
            SemanticMethodCallExpression methodCall => IsValidMethodCall(methodCall, depth, ref nodeCount),
            SemanticConversionExpression conversion =>
                conversion.Target is SemanticValueKind.Number or SemanticValueKind.Text &&
                IsValid(conversion.Value, depth + 1, ref nodeCount),
            SemanticTextTemplateExpression template => IsValidTemplate(template, depth, ref nodeCount),
            SemanticListLiteralExpression list => IsValidList(list, depth, ref nodeCount),
            SemanticRecordLiteralExpression record => IsValidRecord(record, depth, ref nodeCount),
            SemanticMapLiteralExpression map => IsValidMap(map, depth, ref nodeCount),
            SemanticLengthExpression length => IsValid(length.Value, depth + 1, ref nodeCount),
            SemanticTotalExpression total => IsValid(total.Source, depth + 1, ref nodeCount),
            SemanticFilterExpression filter =>
                IsValidIdentifier(filter.ItemName) &&
                IsValid(filter.Source, depth + 1, ref nodeCount) &&
                IsValid(filter.Predicate, depth + 1, ref nodeCount),
            SemanticPlaceholderMappingExpression placeholder =>
                !string.IsNullOrWhiteSpace(placeholder.Note) &&
                placeholder.Note.Length <= 128,
            SemanticApiExpression api =>
                IsValidIdentifier(api.Contract) && !api.Arguments.IsDefault && api.Arguments.Length <= 8 &&
                IsValidArguments(api.Arguments, depth, ref nodeCount),
            SemanticSubscriptExpression subscript =>
                IsValid(subscript.Target, depth + 1, ref nodeCount) &&
                IsValid(subscript.Key, depth + 1, ref nodeCount),
            SemanticCaseFoldExpression caseFold => IsValid(caseFold.Value, depth + 1, ref nodeCount),
            SemanticSortExpression sort =>
                IsValidIdentifier(sort.ItemName) &&
                IsValid(sort.Source, depth + 1, ref nodeCount) &&
                IsValid(sort.Key, depth + 1, ref nodeCount),
            SemanticGeneratorExpression generator =>
                IsValidIdentifier(generator.ItemName) &&
                IsValid(generator.Source, depth + 1, ref nodeCount) &&
                IsValid(generator.Value, depth + 1, ref nodeCount),
            SemanticTupleExpression tuple => IsValid(tuple.Value, depth + 1, ref nodeCount),
            SemanticRangeExpression range =>
                IsValid(range.Start, depth + 1, ref nodeCount) &&
                IsValid(range.End, depth + 1, ref nodeCount),
            SemanticArgumentsExpression arguments => IsValidArguments(arguments, depth, ref nodeCount),
            _ => false
        };
    }

    private static bool IsValidMethodCall(
        SemanticMethodCallExpression call,
        int depth,
        ref int nodeCount)
    {
        if (!IsValidIdentifier(call.Method) ||
            call.Arguments.IsDefault ||
            call.Arguments.Length > 8 ||
            !IsValid(call.Target, depth + 1, ref nodeCount))
        {
            return false;
        }

        foreach (var argument in call.Arguments)
        {
            if (!IsValid(argument, depth + 1, ref nodeCount))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsValidList(
        SemanticListLiteralExpression list,
        int depth,
        ref int nodeCount)
    {
        // A list literal may be empty: a request that asks to iterate "the list []" states a real, if
        // uninhabited, collection, and the loop over it is still a program.
        if (list.Items.IsDefault || list.Items.Length > 64)
        {
            return false;
        }

        foreach (var item in list.Items)
        {
            if (!IsValid(item, depth + 1, ref nodeCount))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsValidRecord(
        SemanticRecordLiteralExpression record,
        int depth,
        ref int nodeCount)
    {
        if (record.Entries.IsDefaultOrEmpty || record.Entries.Length > 64)
        {
            return false;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in record.Entries)
        {
            if (!IsValidIdentifier(entry.Name) ||
                !seen.Add(entry.Name) ||
                !IsValid(entry.Value, depth + 1, ref nodeCount))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsValidMap(
        SemanticMapLiteralExpression map,
        int depth,
        ref int nodeCount)
    {
        if (map.Entries.IsDefault || map.Entries.Length > 64)
        {
            return false;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in map.Entries)
        {
            if (string.IsNullOrWhiteSpace(entry.Name) ||
                entry.Name.Length > 128 ||
                !seen.Add(entry.Name) ||
                !IsValid(entry.Value, depth + 1, ref nodeCount))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsValidArguments(
        SemanticArgumentsExpression arguments,
        int depth,
        ref int nodeCount)
    {
        if (arguments.Values.IsDefaultOrEmpty || arguments.Values.Length > 16)
        {
            return false;
        }

        foreach (var value in arguments.Values)
        {
            if (!IsValid(value, depth + 1, ref nodeCount))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsValidTemplate(
        SemanticTextTemplateExpression template,
        int depth,
        ref int nodeCount)
    {
        if (template.Parts.IsDefaultOrEmpty || template.Parts.Length > 8)
        {
            return false;
        }

        foreach (var part in template.Parts)
        {
            if (!IsValid(part, depth + 1, ref nodeCount))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsValidCallArguments(
        SemanticFunctionCallExpression call,
        int depth,
        ref int nodeCount)
    {
        if (!IsValidIdentifier(call.Name) || call.Arguments.IsDefault || call.Arguments.Length > 128)
        {
            return false;
        }

        foreach (var argument in call.Arguments)
        {
            if (!IsValid(argument, depth + 1, ref nodeCount))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsValidCanonicalNumber(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 128)
        {
            return false;
        }

        var decimalPoint = value.IndexOf('.');
        if (decimalPoint < 0)
        {
            return value.All(char.IsAsciiDigit);
        }

        return decimalPoint > 0 &&
            decimalPoint < value.Length - 1 &&
            value.IndexOf('.', decimalPoint + 1) < 0 &&
            value[..decimalPoint].All(char.IsAsciiDigit) &&
            value[(decimalPoint + 1)..].All(char.IsAsciiDigit);
    }

    private static bool IsValidArguments(
        ImmutableArray<SemanticExpression> arguments, int depth, ref int nodeCount)
    {
        foreach (var argument in arguments)
        {
            if (!IsValid(argument, depth + 1, ref nodeCount))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsValidIdentifier(string? identifier) =>
        !string.IsNullOrWhiteSpace(identifier) && identifier.Length <= 128;
}
