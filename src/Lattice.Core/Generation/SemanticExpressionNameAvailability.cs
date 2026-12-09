using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>Checks whether an expression's names stay within a permitted set.</summary>
internal static class SemanticExpressionNameAvailability
{
    internal static bool ReferencesOnlyAvailableNamesCore(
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

    internal static bool ReferencesAnyNameCore(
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
}
