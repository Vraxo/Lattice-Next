namespace Lattice.Core.Generation;

/// <summary>Index-scanning primitives the input-syntax readers share.</summary>
internal static class SourceCursor
{
    internal static int ConsumeDigits(string value, ref int index, string digits)
    {
        var start = index;
        while (index < value.Length && digits.Contains(value[index]))
        {
            index++;
        }

        return index - start;
    }

    internal static int SkipWhitespace(string value, int index)
    {
        while (index < value.Length && char.IsWhiteSpace(value[index]))
        {
            index++;
        }

        return index;
    }

    internal static bool StartsWith(string value, int index, string prefix) =>
        prefix.Length > 0 &&
        index >= 0 &&
        index + prefix.Length <= value.Length &&
        value.AsSpan(index, prefix.Length).SequenceEqual(prefix.AsSpan());
}
