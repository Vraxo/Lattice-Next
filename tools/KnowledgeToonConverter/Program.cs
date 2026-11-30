using System.Text.Json;
using System.Text.Json.Nodes;
using Toon.Format;

var directories = new[]
{
    "knowledge/domains",
    "knowledge/languages",
    "knowledge/sequences"
};

var converted = 0;

foreach (var directory in directories)
{
    foreach (var jsonPath in Directory.EnumerateFiles(directory, "*.json", SearchOption.AllDirectories))
    {
        var json = File.ReadAllText(jsonPath);
        using var document = JsonDocument.Parse(json);
        var toon = ToonEncoder.Encode(document.RootElement);

        var original = JsonNode.Parse(json)
            ?? throw new InvalidOperationException($"The JSON document is empty: {jsonPath}");
        var decoded = ToonDecoder.Decode(toon, new ToonDecodeOptions { Strict = true });

        if (!JsonNode.DeepEquals(original, decoded))
        {
            throw new InvalidOperationException($"TOON round-trip changed the document: {jsonPath}");
        }

        var toonPath = Path.ChangeExtension(jsonPath, ".toon");
        File.WriteAllText(toonPath, toon + Environment.NewLine);
        File.Delete(jsonPath);
        converted++;

        Console.WriteLine($"Converted {jsonPath}");
    }
}

Console.WriteLine($"Converted and round-trip verified {converted} knowledge documents.");
