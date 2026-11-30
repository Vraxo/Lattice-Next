using System.Collections.Immutable;
using System.Text.Json;
using Lattice.Core.Knowledge;

namespace Lattice.Core.Generation;

public sealed class GenerationLanguagePackLoader
{
    private const string ResourcePrefix = "Lattice.Core.GenerationKnowledge.";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
    };

    public bool TryLoad(
        string? json,
        out GenerationLanguagePack? pack,
        out string? error)
    {
        pack = null;
        error = null;

        if (string.IsNullOrWhiteSpace(json))
        {
            error = "The generation language pack is empty.";
            return false;
        }

        try
        {
            json = KnowledgeDocumentDecoder.DecodeToJsonIfNeeded(json);
            pack = JsonSerializer.Deserialize<GenerationLanguagePack>(json, JsonOptions);
        }
        catch (JsonException exception)
        {
            error = $"The generation language pack is invalid JSON or contains an unsupported field: {exception.Message}";
            return false;
        }

        if (!GenerationLanguagePackValidator.TryValidate(pack, out error))
        {
            pack = null;
            return false;
        }

        return true;
    }

    public bool TryLoadEmbedded(
        out ImmutableDictionary<string, GenerationLanguagePack> packs,
        out string? error)
    {
        packs = ImmutableDictionary.Create<string, GenerationLanguagePack>(StringComparer.OrdinalIgnoreCase);
        error = null;

        var assembly = typeof(GenerationLanguagePackLoader).Assembly;
        var resources = assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal) &&
                (name.EndsWith(".json", StringComparison.Ordinal) || name.EndsWith(".toon", StringComparison.Ordinal)))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        if (resources.Length == 0)
        {
            error = "No embedded generation language packs were found.";
            return false;
        }

        var builder = ImmutableDictionary.CreateBuilder<string, GenerationLanguagePack>(StringComparer.OrdinalIgnoreCase);
        foreach (var resource in resources)
        {
            using var stream = assembly.GetManifestResourceStream(resource);
            if (stream is null)
            {
                error = $"The embedded generation language pack '{resource}' is missing.";
                return false;
            }

            using var reader = new StreamReader(stream);
            if (!TryLoad(reader.ReadToEnd(), out var pack, out error))
            {
                return false;
            }

            if (builder.ContainsKey(pack!.Language))
            {
                error = $"More than one embedded generation pack declares language '{pack.Language}'.";
                return false;
            }

            builder.Add(pack.Language, pack);
        }

        packs = builder.ToImmutable();
        return true;
    }
}
