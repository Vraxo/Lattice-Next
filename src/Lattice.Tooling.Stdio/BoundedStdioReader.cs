using System.Text;

namespace Lattice.Tooling.Stdio;

/// <summary>
/// Bounded reads over an external tool's stdout and stderr: the single response line the
/// protocol allows, and drains capped so a misbehaving process cannot exhaust memory.
/// </summary>
internal static class BoundedStdioReader
{
    private const int MaximumResponseCharacters = 1024 * 1024;

    internal static async Task<string?> ReadResponseLineAsync(
        StreamReader reader,
        CancellationToken cancellationToken)
    {
        var builder = new StringBuilder();
        var buffer = new char[1024];

        while (true)
        {
            var charactersRead = await reader.ReadAsync(
                buffer.AsMemory(),
                cancellationToken);

            if (charactersRead == 0)
            {
                return null;
            }

            var newlineIndex = Array.IndexOf(buffer, '\n', 0, charactersRead);
            var charactersToAppend = newlineIndex < 0 ? charactersRead : newlineIndex;

            if (builder.Length + charactersToAppend > MaximumResponseCharacters)
            {
                throw new InvalidDataException();
            }

            builder.Append(buffer, 0, charactersToAppend);

            if (newlineIndex >= 0)
            {
                for (var index = newlineIndex + 1; index < charactersRead; index++)
                {
                    if (!char.IsWhiteSpace(buffer[index]))
                    {
                        throw new InvalidDataException();
                    }
                }

                return builder.ToString().TrimEnd('\r');
            }
        }
    }

    internal static async Task<string> ReadBoundedToEndAsync(
        StreamReader reader,
        int maximumCharacters)
    {
        var builder = new StringBuilder();
        var buffer = new char[1024];

        while (true)
        {
            var charactersRead = await reader.ReadAsync(buffer.AsMemory());

            if (charactersRead == 0)
            {
                return builder.ToString();
            }

            var remaining = maximumCharacters - builder.Length;

            if (remaining > 0)
            {
                builder.Append(buffer, 0, Math.Min(remaining, charactersRead));
            }
        }
    }
}
