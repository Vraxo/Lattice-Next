namespace Lattice.Core.Generation;

internal static class SemanticFactValueReader
{
    internal static readonly char[] LiteralEntryTrimCharacters = ['{', '}', '\'', '"', ',', '.', ':', ';', ' '];

    /// <summary>Reads one captured name from a fact, trimmed of the punctuation a sentence leaves behind.</summary>
    internal static string? ReadName(SequenceSemanticFact fact, string valueId)
    {
        if (!fact.Values.TryGetValue(valueId, out var value) || string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var name = value.Trim().Trim(LiteralEntryTrimCharacters);
        return name.Length == 0 ? null : name;
    }
}
