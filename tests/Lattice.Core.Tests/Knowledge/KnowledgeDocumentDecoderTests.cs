using System.Text.Json;
using Lattice.Core.Knowledge;
using Xunit;

namespace Lattice.Core.Tests.Knowledge;

public sealed class KnowledgeDocumentDecoderTests
{
    [Fact]
    public void Decodes_a_strict_toon_object_to_json()
    {
        const string toon = """
            formatVersion: 4
            id: sample
            concepts[2]{id,label,kind}:
              entity,Entity,Type
              object,Object,Individual
            """;

        using var document = JsonDocument.Parse(KnowledgeDocumentDecoder.DecodeToJson(toon));

        Assert.Equal(4, document.RootElement.GetProperty("formatVersion").GetInt32());
        Assert.Equal("sample", document.RootElement.GetProperty("id").GetString());
        Assert.Equal(2, document.RootElement.GetProperty("concepts").GetArrayLength());
        Assert.Equal("object", document.RootElement.GetProperty("concepts")[1].GetProperty("id").GetString());
    }

    [Fact]
    public void Preserves_signed_64_bit_integer_values()
    {
        const string toon = """
            value: 9223372036854775807
            """;

        using var document = JsonDocument.Parse(KnowledgeDocumentDecoder.DecodeToJson(toon));

        Assert.Equal(long.MaxValue, document.RootElement.GetProperty("value").GetInt64());
    }

    [Fact]
    public void Rejects_invalid_toon_instead_of_recovering_silently()
    {
        const string toon = """
            concepts[2]{id,label}:
              entity,Entity
            """;

        Assert.Throws<JsonException>(() => KnowledgeDocumentDecoder.DecodeToJson(toon));
    }
}
