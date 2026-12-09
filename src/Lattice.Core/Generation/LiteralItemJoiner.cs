using System.Collections.Immutable;

namespace Lattice.Core.Generation;

/// <summary>Joins already rendered literal items with a literal style's item separator.</summary>
internal static class LiteralItemJoiner
{
    internal delegate bool ItemRenderer(SemanticExpression item, out string rendered);

    internal static bool TryJoin(
        ImmutableArray<SemanticExpression> items,
        string separator,
        ItemRenderer renderItem,
        out string rendered)
    {
        rendered = string.Empty;
        var values = ImmutableArray.CreateBuilder<string>();
        foreach (var item in items)
        {
            if (!renderItem(item, out var renderedItem))
            {
                return false;
            }

            values.Add(renderedItem);
        }

        rendered = string.Join(separator, values);
        return true;
    }
}
