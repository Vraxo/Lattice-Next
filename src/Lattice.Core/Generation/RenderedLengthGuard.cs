namespace Lattice.Core.Generation;

/// <summary>Applies the one rendered-length limit every expression spelling obeys.</summary>
internal static class RenderedLengthGuard
{
    /// <summary>
    /// True when the text is inside <see cref="RenderLimit.MaximumRenderedLength"/>. Child renders use this
    /// alone, because an inner expression may legitimately spell to nothing the caller still accepts.
    /// </summary>
    internal static bool WithinLimit(string rendered) =>
        rendered.Length <= RenderLimit.MaximumRenderedLength;

    /// <summary>True when a whole expression spelled to something non-empty and inside the limit.</summary>
    internal static bool IsRenderable(string rendered) =>
        rendered.Length > 0 && WithinLimit(rendered);
}
