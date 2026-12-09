using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>Collects the names of the function calls an expression contains.</summary>
internal static class SemanticFunctionNameCollector
{
    internal static void CollectFunctionNames(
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
