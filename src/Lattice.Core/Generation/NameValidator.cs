namespace Lattice.Core.Generation;

/// <summary>
/// Validates identifiers, qualified names, and API contract spellings before emission.
/// </summary>
internal static class NameValidator
{
    /// <summary>
    /// Requires a name the pack can spell: one identifier, or identifiers joined by the separator the pack
    /// writes between a module and the member it exposes, such as a library error type.
    /// </summary>
    internal static bool TryRequireQualifiedName(
        string name,
        GenerationLanguagePack pack,
        string description,
        out string qualified,
        out string? error)
    {
        qualified = string.Empty;
        error = null;
        if (string.IsNullOrWhiteSpace(name) || pack.InputSyntax is not { } syntax)
        {
            error = $"The {description} '{name}' is not a name of the '{pack.Language}' language pack.";
            return false;
        }

        var segments = name.Split('.', StringSplitOptions.None);
        if (segments.Length > 4 ||
            segments.Any(segment => !GenerationInputSyntaxParser.IsIdentifier(segment, syntax)))
        {
            error = $"The {description} '{name}' is not a name of the '{pack.Language}' language pack.";
            return false;
        }

        qualified = string.Join(syntax.MemberAccessFormat?.Separator ?? ".", segments);
        return true;
    }

    internal static bool TryRequireIdentifier(
        string name,
        GenerationLanguagePack pack,
        string description,
        out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(name) ||
            pack.InputSyntax is not { } syntax ||
            !GenerationInputSyntaxParser.IsIdentifier(name, syntax))
        {
            error = $"The {description} '{name}' is not an identifier of the '{pack.Language}' language pack.";
            return false;
        }

        return true;
    }

    /// <summary>
    /// Requires that an API contract is spelled like the knowledge spells its ids, so a contract the knowledge
    /// could not have declared is refused before any operation is selected.
    /// </summary>
    internal static bool TryRequireContract(string contract, out string? error)
    {
        if (string.IsNullOrWhiteSpace(contract) ||
            contract.Length > 128 ||
            !contract.All(character =>
                char.IsAsciiLetterOrDigit(character) || character is '-' or '_'))
        {
            error = $"'{contract}' is not a valid API contract identifier.";
            return false;
        }

        error = null;
        return true;
    }
}
