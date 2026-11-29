using System.Collections.Immutable;

namespace Lattice.Core.Generation;

internal static class SemanticExpressionNameAnalyzer
{
    public static bool ReferencesOnlyAvailableNames(
        SemanticExpression expression,
        HashSet<string> availableNames,
        bool allowFunctionCalls = false,
        HashSet<string>? availableFunctions = null) =>
        SemanticExpressionValidator.IsValid(expression) &&
        ReferencesOnlyAvailableNamesCore(expression, availableNames, allowFunctionCalls, availableFunctions);

    public static bool ReferencesAnyName(
        SemanticExpression expression,
        IEnumerable<string> names,
        StringComparer? comparer = null)
    {
        if (!SemanticExpressionValidator.IsValid(expression))
        {
            return false;
        }

        var available = names.ToHashSet(comparer ?? StringComparer.OrdinalIgnoreCase);
        return ReferencesAnyNameCore(expression, available);
    }

    public static ImmutableArray<string> GetFunctionNames(SemanticExpression expression)
    {
        if (!SemanticExpressionValidator.IsValid(expression))
        {
            return ImmutableArray<string>.Empty;
        }

        var names = ImmutableArray.CreateBuilder<string>();
        CollectFunctionNames(expression, names);
        return names.ToImmutable();
    }

    public static ImmutableArray<string> GetReferencedNames(SemanticExpression expression)
    {
        if (!SemanticExpressionValidator.IsValid(expression))
        {
            return ImmutableArray<string>.Empty;
        }

        var names = ImmutableArray.CreateBuilder<string>();
        CollectReferencedNames(expression, names);
        return names.ToImmutable();
    }

    public static ImmutableArray<string> GetBoundNames(SemanticExpression expression)
    {
        if (!SemanticExpressionValidator.IsValid(expression))
        {
            return ImmutableArray<string>.Empty;
        }

        var names = ImmutableArray.CreateBuilder<string>();
        CollectBoundNames(expression, names);
        return names.ToImmutable();
    }

    private static void CollectBoundNames(
        SemanticExpression expression,
        ImmutableArray<string>.Builder names)
    {
        switch (expression)
        {
            case SemanticApiExpression api:
                foreach (var argument in api.Arguments)
                {
                    CollectBoundNames(argument, names);
                }

                break;
            case SemanticSortExpression sort:
                AddBoundName(names, sort.ItemName);
                CollectBoundNames(sort.Source, names);
                CollectBoundNames(sort.Key, names);
                break;
            case SemanticGeneratorExpression generator:
                AddBoundName(names, generator.ItemName);
                CollectBoundNames(generator.Source, names);
                CollectBoundNames(generator.Value, names);
                break;
            case SemanticFunctionCallExpression call:
                foreach (var argument in call.Arguments)
                {
                    CollectBoundNames(argument, names);
                }

                break;
            case SemanticMemberAccessExpression member:
                CollectBoundNames(member.Target, names);
                break;
            case SemanticMethodCallExpression methodCall:
                CollectBoundNames(methodCall.Target, names);
                foreach (var argument in methodCall.Arguments)
                {
                    CollectBoundNames(argument, names);
                }

                break;
            case SemanticConversionExpression conversion:
                CollectBoundNames(conversion.Value, names);
                break;
            case SemanticTextTemplateExpression template:
                foreach (var part in template.Parts)
                {
                    CollectBoundNames(part, names);
                }

                break;
            case SemanticListLiteralExpression list:
                foreach (var item in list.Items)
                {
                    CollectBoundNames(item, names);
                }

                break;
            case SemanticRecordLiteralExpression record:
                foreach (var entry in record.Entries)
                {
                    CollectBoundNames(entry.Value, names);
                }

                break;
            case SemanticUnaryExpression unary:
                CollectBoundNames(unary.Operand, names);
                break;
            case SemanticBinaryExpression binary:
                CollectBoundNames(binary.Left, names);
                CollectBoundNames(binary.Right, names);
                break;
            case SemanticMapLiteralExpression map:
                foreach (var entry in map.Entries)
                {
                    CollectBoundNames(entry.Value, names);
                }

                break;
            case SemanticLengthExpression length:
                CollectBoundNames(length.Value, names);
                break;
            case SemanticTotalExpression total:
                CollectBoundNames(total.Source, names);
                break;
            case SemanticFilterExpression filter:
                AddBoundName(names, filter.ItemName);
                CollectBoundNames(filter.Source, names);
                CollectBoundNames(filter.Predicate, names);
                break;
            case SemanticSubscriptExpression subscript:
                CollectBoundNames(subscript.Target, names);
                CollectBoundNames(subscript.Key, names);
                break;
            case SemanticCaseFoldExpression caseFold:
                CollectBoundNames(caseFold.Value, names);
                break;
            case SemanticTupleExpression tuple:
                CollectBoundNames(tuple.Value, names);
                break;
            case SemanticRangeExpression range:
                CollectBoundNames(range.Start, names);
                CollectBoundNames(range.End, names);
                break;
            case SemanticArgumentsExpression arguments:
                foreach (var value in arguments.Values)
                {
                    CollectBoundNames(value, names);
                }

                break;
        }
    }

    private static void AddBoundName(ImmutableArray<string>.Builder names, string name)
    {
        if (!string.IsNullOrEmpty(name) &&
            !names.Any(existing => string.Equals(existing, name, StringComparison.Ordinal)))
        {
            names.Add(name);
        }
    }

    private static void CollectReferencedNames(
        SemanticExpression expression,
        ImmutableArray<string>.Builder names)
    {
        switch (expression)
        {
            case SemanticApiExpression api:
                foreach (var argument in api.Arguments)
                {
                    CollectReferencedNames(argument, names);
                }

                break;
            case SemanticNameExpression name:
                if (!names.Any(existing => string.Equals(existing, name.Name, StringComparison.Ordinal)))
                {
                    names.Add(name.Name);
                }

                break;
            case SemanticFunctionCallExpression call:
                foreach (var argument in call.Arguments)
                {
                    CollectReferencedNames(argument, names);
                }

                break;
            case SemanticMemberAccessExpression member:
                CollectReferencedNames(member.Target, names);
                break;
            case SemanticMethodCallExpression methodCall:
                CollectReferencedNames(methodCall.Target, names);
                foreach (var argument in methodCall.Arguments)
                {
                    CollectReferencedNames(argument, names);
                }

                break;
            case SemanticConversionExpression conversion:
                CollectReferencedNames(conversion.Value, names);
                break;
            case SemanticTextTemplateExpression template:
                foreach (var part in template.Parts)
                {
                    CollectReferencedNames(part, names);
                }

                break;
            case SemanticListLiteralExpression list:
                foreach (var item in list.Items)
                {
                    CollectReferencedNames(item, names);
                }

                break;
            case SemanticRecordLiteralExpression record:
                foreach (var entry in record.Entries)
                {
                    CollectReferencedNames(entry.Value, names);
                }

                break;
            case SemanticUnaryExpression unary:
                CollectReferencedNames(unary.Operand, names);
                break;
            case SemanticBinaryExpression binary:
                CollectReferencedNames(binary.Left, names);
                CollectReferencedNames(binary.Right, names);
                break;
            case SemanticMapLiteralExpression map:
                foreach (var entry in map.Entries)
                {
                    CollectReferencedNames(entry.Value, names);
                }

                break;
            case SemanticLengthExpression length:
                CollectReferencedNames(length.Value, names);
                break;
            case SemanticTotalExpression total:
                CollectReferencedNames(total.Source, names);
                break;
            case SemanticFilterExpression filter:
                CollectReferencedNames(filter.Source, names);
                CollectReferencedNames(filter.Predicate, names);
                break;
            case SemanticSubscriptExpression subscript:
                CollectReferencedNames(subscript.Target, names);
                CollectReferencedNames(subscript.Key, names);
                break;
            case SemanticCaseFoldExpression caseFold:
                CollectReferencedNames(caseFold.Value, names);
                break;
            case SemanticSortExpression sort:
                CollectReferencedNames(sort.Source, names);
                CollectReferencedNames(sort.Key, names);
                break;
            case SemanticGeneratorExpression generator:
                CollectReferencedNames(generator.Source, names);
                CollectReferencedNames(generator.Value, names);
                break;
            case SemanticTupleExpression tuple:
                CollectReferencedNames(tuple.Value, names);
                break;
            case SemanticRangeExpression range:
                CollectReferencedNames(range.Start, names);
                CollectReferencedNames(range.End, names);
                break;
            case SemanticArgumentsExpression arguments:
                foreach (var value in arguments.Values)
                {
                    CollectReferencedNames(value, names);
                }

                break;
        }
    }

    private static bool ReferencesOnlyAvailableNamesCore(
        SemanticExpression expression,
        HashSet<string> availableNames,
        bool allowFunctionCalls,
        HashSet<string>? availableFunctions) => expression switch
    {
        SemanticApiExpression api => api.Arguments.All(argument => ReferencesOnlyAvailableNamesCore(
            argument, availableNames, allowFunctionCalls, availableFunctions)),
        SemanticNameExpression name => availableNames.Contains(name.Name),
        SemanticMemberAccessExpression member =>
            ReferencesOnlyAvailableNamesCore(
                member.Target, availableNames, allowFunctionCalls, availableFunctions),
        SemanticProgramArgumentExpression => true,
        SemanticNumberExpression or SemanticTextExpression or SemanticBooleanExpression => true,
        SemanticFunctionCallExpression call =>
            allowFunctionCalls &&
            (availableFunctions is null || availableFunctions.Contains(call.Name)) &&
            call.Arguments.All(argument => ReferencesOnlyAvailableNamesCore(
                argument, availableNames, allowFunctionCalls, availableFunctions)),
        SemanticMethodCallExpression methodCall =>
            ReferencesOnlyAvailableNamesCore(
                methodCall.Target, availableNames, allowFunctionCalls, availableFunctions) &&
            methodCall.Arguments.All(argument => ReferencesOnlyAvailableNamesCore(
                argument, availableNames, allowFunctionCalls, availableFunctions)),
        SemanticUnaryExpression unary =>
            ReferencesOnlyAvailableNamesCore(
                unary.Operand, availableNames, allowFunctionCalls, availableFunctions),
        SemanticConversionExpression conversion =>
            ReferencesOnlyAvailableNamesCore(
                conversion.Value, availableNames, allowFunctionCalls, availableFunctions),
        SemanticTextTemplateExpression template =>
            template.Parts.All(part => ReferencesOnlyAvailableNamesCore(
                part, availableNames, allowFunctionCalls, availableFunctions)),
        SemanticBinaryExpression binary =>
            ReferencesOnlyAvailableNamesCore(
                binary.Left, availableNames, allowFunctionCalls, availableFunctions) &&
            ReferencesOnlyAvailableNamesCore(
                binary.Right, availableNames, allowFunctionCalls, availableFunctions),
        SemanticListLiteralExpression list =>
            list.Items.All(item => ReferencesOnlyAvailableNamesCore(
                item, availableNames, allowFunctionCalls, availableFunctions)),
        SemanticRecordLiteralExpression record =>
            record.Entries.All(entry => ReferencesOnlyAvailableNamesCore(
                entry.Value, availableNames, allowFunctionCalls, availableFunctions)),
        SemanticMapLiteralExpression map =>
            map.Entries.All(entry => ReferencesOnlyAvailableNamesCore(
                entry.Value, availableNames, allowFunctionCalls, availableFunctions)),
        SemanticFilterExpression filter =>
            ReferencesOnlyAvailableNamesCore(filter.Source, availableNames, allowFunctionCalls, availableFunctions) &&
            ReferencesOnlyAvailableNamesCore(filter.Predicate, availableNames, allowFunctionCalls, availableFunctions),
        SemanticTotalExpression total =>
            ReferencesOnlyAvailableNamesCore(total.Source, availableNames, allowFunctionCalls, availableFunctions),
        SemanticLengthExpression length =>
            ReferencesOnlyAvailableNamesCore(
                length.Value, availableNames, allowFunctionCalls, availableFunctions),
        SemanticArgumentsExpression arguments =>
            arguments.Values.All(value => ReferencesOnlyAvailableNamesCore(
                value, availableNames, allowFunctionCalls, availableFunctions)),
        SemanticRangeExpression range =>
            ReferencesOnlyAvailableNamesCore(range.Start, availableNames, allowFunctionCalls, availableFunctions) &&
            ReferencesOnlyAvailableNamesCore(range.End, availableNames, allowFunctionCalls, availableFunctions),
        _ => false
    };

    private static bool ReferencesAnyNameCore(
        SemanticExpression expression,
        HashSet<string> names) => expression switch
    {
        SemanticApiExpression api => api.Arguments.Any(argument => ReferencesAnyNameCore(argument, names)),
        SemanticNameExpression name => names.Contains(name.Name),
        SemanticMemberAccessExpression member => ReferencesAnyNameCore(member.Target, names),
        SemanticProgramArgumentExpression => false,
        SemanticFunctionCallExpression call =>
            call.Arguments.Any(argument => ReferencesAnyNameCore(argument, names)),
        SemanticMethodCallExpression methodCall =>
            ReferencesAnyNameCore(methodCall.Target, names) ||
            methodCall.Arguments.Any(argument => ReferencesAnyNameCore(argument, names)),
        SemanticUnaryExpression unary => ReferencesAnyNameCore(unary.Operand, names),
        SemanticConversionExpression conversion => ReferencesAnyNameCore(conversion.Value, names),
        SemanticTextTemplateExpression template =>
            template.Parts.Any(part => ReferencesAnyNameCore(part, names)),
        SemanticBinaryExpression binary =>
            ReferencesAnyNameCore(binary.Left, names) || ReferencesAnyNameCore(binary.Right, names),
        SemanticListLiteralExpression list => list.Items.Any(item => ReferencesAnyNameCore(item, names)),
        SemanticRecordLiteralExpression record =>
            record.Entries.Any(entry => ReferencesAnyNameCore(entry.Value, names)),
        SemanticMapLiteralExpression map =>
            map.Entries.Any(entry => ReferencesAnyNameCore(entry.Value, names)),
        SemanticLengthExpression length => ReferencesAnyNameCore(length.Value, names),
        SemanticTotalExpression total => ReferencesAnyNameCore(total.Source, names),
        SemanticFilterExpression filter =>
            ReferencesAnyNameCore(filter.Source, names) || ReferencesAnyNameCore(filter.Predicate, names),
        SemanticArgumentsExpression arguments =>
            arguments.Values.Any(value => ReferencesAnyNameCore(value, names)),
        SemanticRangeExpression range =>
            ReferencesAnyNameCore(range.Start, names) || ReferencesAnyNameCore(range.End, names),
        _ => false
    };

    private static void CollectFunctionNames(
        SemanticExpression expression,
        ImmutableArray<string>.Builder names)
    {
        switch (expression)
        {
            case SemanticApiExpression api:
                foreach (var argument in api.Arguments)
                {
                    CollectFunctionNames(argument, names);
                }

                break;
            case SemanticFunctionCallExpression call:
                names.Add(call.Name);
                foreach (var argument in call.Arguments)
                {
                    CollectFunctionNames(argument, names);
                }
                break;
            case SemanticMethodCallExpression methodCall:
                foreach (var argument in methodCall.Arguments)
                {
                    CollectFunctionNames(argument, names);
                }

                break;
            case SemanticUnaryExpression unary:
                CollectFunctionNames(unary.Operand, names);
                break;
            case SemanticBinaryExpression binary:
                CollectFunctionNames(binary.Left, names);
                CollectFunctionNames(binary.Right, names);
                break;
            case SemanticConversionExpression conversion:
                CollectFunctionNames(conversion.Value, names);
                break;
            case SemanticTextTemplateExpression template:
                foreach (var part in template.Parts)
                {
                    CollectFunctionNames(part, names);
                }

                break;
            case SemanticListLiteralExpression list:
                foreach (var item in list.Items)
                {
                    CollectFunctionNames(item, names);
                }

                break;
            case SemanticRecordLiteralExpression record:
                foreach (var entry in record.Entries)
                {
                    CollectFunctionNames(entry.Value, names);
                }

                break;
        }
    }
}
