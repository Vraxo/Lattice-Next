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
        content = content.Insert(content.Length - 1, new string('x', 24_576));
        var observation = new ToolObservation("community-tool", content);

        Assert.False(ToolObservationEvidenceParser.TryCreateStructured(
            observation,
            out _));
    }

    [Fact]
    public void Accepts_bounded_process_output_alongside_typed_diagnostic_fields()
    {
        var output = new string('x', 4_096);
        var observation = new ToolObservation(
            "lattice_pi_shell",
            JsonSerializer.Serialize(new
            {
                shell = "bash",
                status = "completed",
                exitCodeText = "0",
                durationSecondsText = "0.12",
                truncated = false,
                fullOutputAvailable = false,
                output
            }),
            "call_shell_1",
            "lattice_pi_shell");

        Assert.True(ToolObservationEvidenceParser.TryCreateStructured(
            observation,
            out var evidence));
        Assert.Equal("call_shell_1", evidence.ToolCallId);
        Assert.Equal(output, evidence.Properties.Single(property => property.Name == "output").TextValue);
    }

    [Fact]
    public void Skips_missing_optional_bindings_and_retains_declared_acceptance_metadata()
    {
        var acceptance = new ToolObservationAcceptance(
            "stdout-matches",
            "Program stdout matches the explicitly requested value.",
            "passed",
            "failed");
        var descriptor = new ToolDescriptor(
            "lattice_run_generated_program",
            "Generated program runner",
            "Runs a generated program.",
            [],
            ObservationBindings:
            [
                new ToolObservationBinding(
                    "status",
                    "generated-program-run",
                    "execution-status",
                    ToolObservationValueType.String),
                new ToolObservationBinding(
                    "acceptanceAssessment",
                    "generated-program-run",
                    "stdout-acceptance",
                    ToolObservationValueType.String,
                    Required: false,
                    Acceptance: acceptance)
            ]);

        var withoutAcceptance = new ToolObservation(
            "lattice_run_generated_program",
            """{"status":"exited"}""",
            "call_without_acceptance",
            "lattice_run_generated_program");

        Assert.True(ToolObservationEvidenceParser.TryCreateBound(
            withoutAcceptance,
            descriptor,
            out var ordinaryEvidence));
        Assert.Single(ordinaryEvidence);

        var withAcceptance = new ToolObservation(
            "lattice_run_generated_program",
            """{"status":"exited","acceptanceAssessment":"passed"}""",
            "call_with_acceptance",
            "lattice_run_generated_program");

        Assert.True(ToolObservationEvidenceParser.TryCreateBound(
            withAcceptance,
            descriptor,
            out var acceptanceEvidence));
        var projectedAcceptance = Assert.Single(
            acceptanceEvidence.Where(item => item.Acceptance is not null));

        Assert.Equal("passed", projectedAcceptance.Value);
        Assert.Equal("stdout-matches", projectedAcceptance.Acceptance?.CriterionId);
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
