namespace Lattice.Core.Generation;

/// <summary>The identifier and capability spelling rules every language-pack section shares.</summary>
internal static class LanguagePackIdentifierRules
{
    internal static bool IsIdentifier(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Length <= 80 &&
        value.All(character =>
            char.IsAsciiLetterOrDigit(character) ||
            character is '-' or '_');

    internal static bool IsCapabilityIdentifier(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 120)
        {
            return false;
        }

        var segments = value.Split(':');
        return segments.Length is 1 or 2 && segments.All(IsIdentifier);
    }

    internal static bool IsFileExtension(string value) =>
        value.Length is > 0 and <= 16 &&
        value.All(char.IsAsciiLetterOrDigit);
}
