using Lattice.Client;
using Lattice.Core.Generation;

namespace Lattice.Runtime;

internal static class GeneratedArtifactFactory
{
    public static LatticeGeneratedArtifact? TryCreate(
        string fileStem,
        GenerationLanguagePack languagePack,
        string content)
    {
        ArgumentNullException.ThrowIfNull(fileStem);
        ArgumentNullException.ThrowIfNull(languagePack);
        ArgumentNullException.ThrowIfNull(content);

        if (string.IsNullOrWhiteSpace(content) ||
            string.IsNullOrWhiteSpace(languagePack.FileExtension) ||
            !IsSafeFileNameSegment(fileStem) ||
            !IsSafeFileNameSegment(languagePack.FileExtension))
        {
            return null;
        }

        return new LatticeGeneratedArtifact(
            $"{fileStem}.{languagePack.FileExtension}",
            languagePack.Language,
            content);
    }

    private static bool IsSafeFileNameSegment(string value) =>
        value.Length is > 0 and <= 80 &&
        value.All(character =>
            char.IsAsciiLetterOrDigit(character) ||
            character is '-' or '_');
}
