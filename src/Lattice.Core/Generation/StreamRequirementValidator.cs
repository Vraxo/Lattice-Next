namespace Lattice.Core.Generation;

/// <summary>Checks that a stream the program reads or writes through has already been opened.</summary>
internal static class StreamRequirementValidator
{
    internal static bool TryRequireStream(
        string streamName,
        IReadOnlySet<string> defined,
        out string? error)
    {
        error = null;
        if (!defined.Contains(streamName))
        {
            error = $"The program reads or writes the stream '{streamName}' before opening it.";
            return false;
        }

        return true;
    }
}
