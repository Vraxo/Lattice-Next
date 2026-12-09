using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>Collects the variable references in an expression, in first-appearance order.</summary>
internal static class SemanticReferencedNameCollector
{
    internal static void CollectReferencedNames(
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
}
