using System.Text.Json;
using Toon.Format;

namespace Lattice.Core.Knowledge;

public static class KnowledgeDocumentDecoder
{
    public static string DecodeToJson(string toon)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(toon);

        try
        {
            var document = ToonDecoder.Decode(toon, new ToonDecodeOptions { Strict = true });
            return document?.ToJsonString()
                ?? throw new JsonException("The TOON knowledge document is empty.");
        }
        catch (ToonFormatException exception)
        {
            throw new JsonException("The TOON knowledge document is invalid.", exception);
        }
    }
}
