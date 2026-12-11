using System.Text;

namespace Lattice.Runtime;

/// <summary>Turns arbitrary profile text into a lower-case identifier with single underscores.</summary>
internal static class RuntimeIdentifier
{
    internal static string CreateIdentifier(string value)
    {
        var characters = value.Select(character => char.IsAsciiLetterOrDigit(character)
            ? char.ToLowerInvariant(character)
            : '_').ToArray();
        var builder = new System.Text.StringBuilder(characters.Length);
        var previousUnderscore = false;
        foreach (var character in characters)
        {
            if (character == '_')
            {
                if (!previousUnderscore && builder.Length > 0)
                {
                    builder.Append('_');
                }

                previousUnderscore = true;
                continue;
            }

            builder.Append(character);
            previousUnderscore = false;
        }

        if (builder.Length == 0 || char.IsAsciiDigit(builder[0]))
        {
            builder.Insert(0, "value_");
        }

        return builder.ToString();
    }
}
