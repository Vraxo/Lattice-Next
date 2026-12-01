using System.Text.Json;
using Lattice.Core.Reasoning;
using Lattice.Core.Tools;
using Xunit;

namespace Lattice.Core.Tests.Tools;

public sealed class ToolObservationStructuredEvidenceTests
{
    [Fact]
    public void Projects_bounded_flat_json_primitives_with_external_provenance()
    {
        var observation = new ToolObservation(
            "community-tool",
            """{"title":"Quiet park","distance":1.25,"accessible":true,"note":null}""",
            "call_42",
            "lookup");

        Assert.True(ToolObservationEvidenceParser.TryCreateStructured(
            observation,
            out var evidence));

        Assert.Equal("community-tool", evidence.ToolId);
        Assert.Equal("call_42", evidence.ToolCallId);
        Assert.Equal("lookup", evidence.FunctionName);
        Assert.Equal(KnowledgeSourceKind.ExternalObservation, evidence.Source.Kind);
        Assert.Equal("call_42", evidence.Source.SourceId);
        Assert.DoesNotContain(observation.Content, evidence.Source.SourceText);

        Assert.Collection(
            evidence.Properties,
            title =>
            {
                Assert.Equal("title", title.Name);
                Assert.Equal(JsonValueKind.String, title.Kind);
                Assert.Equal("Quiet park", title.TextValue);
                Assert.Null(title.NumericValue);
            },
            distance =>
            {
                Assert.Equal("distance", distance.Name);
                Assert.Equal(JsonValueKind.Number, distance.Kind);
                Assert.Equal(1.25m, distance.NumericValue);
            },
            accessible =>
            {
                Assert.Equal("accessible", accessible.Name);
                Assert.Equal(JsonValueKind.True, accessible.Kind);
                Assert.True(accessible.BooleanValue);
            },
            note =>
            {
                Assert.Equal("note", note.Name);
                Assert.Equal(JsonValueKind.Null, note.Kind);
                Assert.Null(note.TextValue);
                Assert.Null(note.NumericValue);
                Assert.Null(note.BooleanValue);
            });
    }

    [Theory]
    [InlineData("""[{"value":1}]""")]
    [InlineData("""{"nested":{"value":1}}""")]
    [InlineData("""{"items":[1,2]}""")]
    [InlineData("""{"value":1,"value":2}""")]
    [InlineData("""{"value":""")]
    public void Rejects_non_flat_or_invalid_json_results(string content)
    {
        var observation = new ToolObservation("community-tool", content);

        Assert.False(ToolObservationEvidenceParser.TryCreateStructured(
            observation,
            out _));
    }

    [Fact]
    public void Rejects_structured_results_that_exceed_the_size_limit()
    {
        var content = """{"value":"x"}""";
        content = content.Insert(content.Length - 1, new string('x', 16_384));
        var observation = new ToolObservation("community-tool", content);

        Assert.False(ToolObservationEvidenceParser.TryCreateStructured(
            observation,
            out _));
    }

    [Fact]
    public void Rejects_objects_from_the_numeric_scalar_projection()
    {
        var observation = new ToolObservation(
            "community-tool",
            """{"value":12}""");

        Assert.False(ToolObservationEvidenceParser.TryCreateNumeric(
            observation,
            out _));
    }
}
