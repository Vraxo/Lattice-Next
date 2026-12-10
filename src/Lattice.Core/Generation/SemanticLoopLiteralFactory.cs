using System.Collections.Immutable;
using static Lattice.Core.Generation.SemanticFactValueReader;

namespace Lattice.Core.Generation;

/// <summary>
/// Turns a declared collection item into its literal expression form.
/// </summary>
internal static class SemanticLoopLiteralFactory
{
    internal static SemanticExpression ToLiteralExpression(SemanticCollectionItem item)
    {
        if (item.Kind == SemanticCollectionItemKind.Text)
        {
            return new SemanticTextExpression(item.Value);
        }

        var value = item.Value.Trim();
        return value.StartsWith('-') && value.Length > 1
            ? new SemanticUnaryExpression(
                SemanticExpressionOperator.Negative,
                new SemanticNumberExpression(value[1..]))
            : new SemanticNumberExpression(value);
    }
}
