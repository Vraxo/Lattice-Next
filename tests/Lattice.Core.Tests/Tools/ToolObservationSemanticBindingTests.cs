using System.Collections.Immutable;
using System.Text.Json;
using Lattice.Core.Reasoning;
using Lattice.Core.Tools;
using Xunit;

namespace Lattice.Core.Tests.Tools;

public sealed class ToolObservationSemanticBindingTests
{
    [Fact]
    public void Projects_only_explicitly_bound_properties_with_semantic_identity_and_provenance()
    {
        var descriptor = new ToolDescriptor(
            "weather.lookup",
            "Weather lookup",
            "Returns current weather.",
            ImmutableArray<ToolInputDescriptor>.Empty,
            ObservationBindings:
            [
                new ToolObservationBinding(
                    "temperature",
                    "outdoor-weather",
                    "temperature-celsius",
                    ToolObservationValueType.Number,
                    900),
                new ToolObservationBinding(
                    "condition",
                    "outdoor-weather",
                    "weather-condition",
                    ToolObservationValueType.String)
            ]);
        var observation = new ToolObservation(
            "weather.lookup",
            """{"temperature":18.5,"condition":"cloudy","providerNote":"unverified"}""",
            "call_weather_1",
            "lookup_weather");

        Assert.True(ToolObservationEvidenceParser.TryCreateBound(
            observation,
            descriptor,
            out var evidence));

        Assert.Collection(
            evidence,
            temperature =>
            {
                Assert.Equal("outdoor-weather", temperature.Subject);
                Assert.Equal("temperature-celsius", temperature.AttributeName);
                Assert.Equal(18.5m, temperature.Value);
                Assert.Equal(KnowledgeSourceKind.ExternalObservation, temperature.Source.Kind);
                Assert.Equal("call_weather_1", temperature.Source.SourceId);
                Assert.Equal("weather.lookup", temperature.ToolId);
                Assert.Equal("call_weather_1", temperature.ToolCallId);
                Assert.Equal("lookup_weather", temperature.FunctionName);
                Assert.True(temperature.FreshUntil > temperature.RetrievedAt);
                Assert.True((temperature.FreshUntil - temperature.RetrievedAt).TotalSeconds <= 900);
            },
            condition =>
            {
                Assert.Equal("outdoor-weather", condition.Subject);
                Assert.Equal("weather-condition", condition.AttributeName);
                Assert.Equal("cloudy", condition.Value);
            });

        Assert.DoesNotContain(evidence, item => item.AttributeName == "providerNote");
    }

    [Fact]
    public void Binds_shell_diagnostics_without_losing_call_provenance_when_output_is_large()
    {
        var descriptor = new ToolDescriptor(
            "lattice_pi_shell",
            "Pi Shell",
            "Runs an approved shell command.",
            ImmutableArray<ToolInputDescriptor>.Empty,
            ObservationBindings:
            [
                new ToolObservationBinding(
                    "status",
                    "pi-shell-command",
                    "execution-status",
                    ToolObservationValueType.String),
                new ToolObservationBinding(
                    "exitCodeText",
                    "pi-shell-command",
                    "exit-code",
                    ToolObservationValueType.String),
                new ToolObservationBinding(
                    "truncated",
                    "pi-shell-command",
                    "output-truncated",
                    ToolObservationValueType.Boolean)
            ]);
        var observation = new ToolObservation(
            "lattice_pi_shell",
            JsonSerializer.Serialize(new
            {
                shell = "bash",
                status = "failed",
                exitCode = 7,
                exitCodeText = "7",
                durationSeconds = 0.12,
                durationSecondsText = "0.12",
                output = new string('x', 4_096),
                truncated = false,
                fullOutputAvailable = false
            }),
            "call_shell_7",
            "lattice_pi_shell");

        Assert.True(ToolObservationEvidenceParser.TryCreateBound(
            observation,
            descriptor,
            out var evidence));

        Assert.Collection(
            evidence,
            status =>
            {
                Assert.Equal("execution-status", status.AttributeName);
                Assert.Equal("failed", status.Value);
                Assert.Equal("lattice_pi_shell", status.ToolId);
                Assert.Equal("call_shell_7", status.ToolCallId);
                Assert.Equal("call_shell_7", status.Source.SourceId);
            },
            exitCode =>
            {
                Assert.Equal("exit-code", exitCode.AttributeName);
                Assert.Equal("7", exitCode.Value);
                Assert.Equal("call_shell_7", exitCode.ToolCallId);
            },
            truncated =>
            {
                Assert.Equal("output-truncated", truncated.AttributeName);
                Assert.Equal(false, truncated.Value);
                Assert.Equal("call_shell_7", truncated.ToolCallId);
            });
    }

    [Fact]
    public void Rejects_a_bound_property_with_the_wrong_json_type()
    {
        var descriptor = CreateDescriptor(ToolObservationValueType.Number);
        var observation = new ToolObservation(
            "weather.lookup",
            """{"temperature":"18.5"}""");

        Assert.False(ToolObservationEvidenceParser.TryCreateBound(
            observation,
            descriptor,
            out var evidence));
        Assert.Empty(evidence);
    }

    [Fact]
    public void Rejects_observations_from_a_different_tool()
    {
        var descriptor = CreateDescriptor(ToolObservationValueType.Number);
        var observation = new ToolObservation(
            "different-tool",
            """{"temperature":18.5}""");

        Assert.False(ToolObservationEvidenceParser.TryCreateBound(
            observation,
            descriptor,
            out _));
    }

    [Fact]
    public void Rejects_a_binding_when_its_property_is_missing()
    {
        var descriptor = CreateDescriptor(ToolObservationValueType.Number);
        var observation = new ToolObservation(
            "weather.lookup",
            """{"humidity":65}""");

        Assert.False(ToolObservationEvidenceParser.TryCreateBound(
            observation,
            descriptor,
            out _));
    }

    [Fact]
    public void Rejects_bindings_without_a_structured_result()
    {
        var descriptor = CreateDescriptor(ToolObservationValueType.Number);
        var observation = new ToolObservation("weather.lookup", "18.5");

        Assert.False(ToolObservationEvidenceParser.TryCreateBound(
            observation,
            descriptor,
            out _));
    }

    private static ToolDescriptor CreateDescriptor(ToolObservationValueType valueType) =>
        new(
            "weather.lookup",
            "Weather lookup",
            "Returns current weather.",
            ImmutableArray<ToolInputDescriptor>.Empty,
            ObservationBindings:
            [
                new ToolObservationBinding(
                    "temperature",
                    "outdoor-weather",
                    "temperature-celsius",
                    valueType)
            ]);
}
