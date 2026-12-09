namespace Lattice.Core.Generation;

/// <summary>
/// Turns the words a request uses for a class into an identifier: a name the request already writes as
/// one is kept, and a multi-word identity is joined with capitalized words.
/// </summary>
internal static class ClassNameDeriver
{
    /// <summary>The separators a request's multi-word class identity is read through.</summary>
    private static readonly char[] ClassIdentitySeparators =
        [' ', '\t', '\r', '\n', '-', '_', ',', '.', ':', ';', '/', '\\'];

    internal static bool TryDeriveClassName(string words, out string className)
    {
        className = string.Empty;
        if (string.IsNullOrWhiteSpace(words))
        {
            return false;
        }

        var trimmed = words.Trim();
        var derived = IsIdentifierCharacters(trimmed)
            ? trimmed
            : string.Concat(trimmed
                .Split(
                    ClassIdentitySeparators,
                    StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(word => char.ToUpperInvariant(word[0]) + word[1..].ToLowerInvariant()));
        if (derived.Length == 0 || derived.Length > 128 || !IsIdentifierCharacters(derived))
        {
            return false;
        }

        className = derived;
        return true;
    }

    private static bool IsIdentifierCharacters(string value) =>
        (char.IsLetter(value[0]) || value[0] == '_') &&
        value.All(character => char.IsLetterOrDigit(character) || character == '_');
}
