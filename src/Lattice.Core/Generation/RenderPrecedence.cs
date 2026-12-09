namespace Lattice.Core.Generation;

/// <summary>The precedence values the language-neutral model assigns while spelling expressions.</summary>
internal static class RenderPrecedence
{
    /// <summary>Names, literals, and calls bind tighter than any pack-declared operator.</summary>
    internal const int Primary = 101;
}
