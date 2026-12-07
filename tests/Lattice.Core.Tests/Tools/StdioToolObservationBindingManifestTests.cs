using Lattice.Tooling.Stdio;
using Xunit;

namespace Lattice.Core.Tests.Tools;

public sealed class StdioToolObservationBindingManifestTests
{
    [Fact]
    public void Discovers_explicit_observation_bindings_from_a_manifest()
    {
        WithManifest(
            """
            {
              "protocolVersion": 1,
              "id": "laptop.lookup",
              "name": "Laptop lookup",
              "description": "Returns a laptop price.",
              "command": "python",
              "inputs": [],
              "observationBindings": [
                {
                  "property": "price",
                  "subject": "Aster 14",
                  "attribute": "total-cost",
                  "type": "number",
                  "freshnessSeconds": 900,
                  "currencySymbol": "$"
                }
              ]
            }
            """,
            tools =>
            {
                var binding = Assert.Single(tools).Descriptor.ObservationBindings.Single();

                Assert.Equal("price", binding.PropertyName);
                Assert.Equal("Aster 14", binding.Subject);
                Assert.Equal("total-cost", binding.AttributeName);
                Assert.Equal(Lattice.Core.Tools.ToolObservationValueType.Number, binding.ValueType);
                Assert.Equal(900, binding.FreshnessSeconds);
                Assert.Equal("$", binding.CurrencySymbol);
            });
    }

    [Fact]
    public void Accepts_boolean_observation_bindings()
    {
        WithManifest(
            """
            {
              "protocolVersion": 1,
              "id": "laptop.lookup",
              "name": "Laptop lookup",
              "description": "Returns laptop features.",
              "command": "python",
              "inputs": [],
              "observationBindings": [
                {
                  "property": "waterproof",
                  "subject": "Aster 14",
                  "attribute": "waterproof",
                  "type": "boolean"
                }
              ]
            }
            """,
            tools =>
            {
                var binding = Assert.Single(tools).Descriptor.ObservationBindings.Single();

                Assert.Equal(Lattice.Core.Tools.ToolObservationValueType.Boolean, binding.ValueType);
                Assert.Null(binding.CurrencySymbol);
            });
    }

    [Fact]
    public void Accepts_numeric_observation_bindings_with_explicit_units()
    {
        WithManifest(
            """
            {
              "protocolVersion": 1,
              "id": "laptop.lookup",
              "name": "Laptop lookup",
              "description": "Returns laptop specifications.",
              "command": "python",
              "inputs": [],
              "observationBindings": [
                {
                  "property": "batteryLife",
                  "subject": "Aster 14",
                  "attribute": "battery-life",
                  "type": "number",
                  "unit": "hours"
                }
              ]
            }
            """,
            tools =>
            {
                var binding = Assert.Single(tools).Descriptor.ObservationBindings.Single();

                Assert.Equal(Lattice.Core.Tools.ToolObservationValueType.Number, binding.ValueType);
                Assert.Equal("hours", binding.Unit);
                Assert.Null(binding.CurrencySymbol);
            });
    }

    [Fact]
    public void Discovers_optional_acceptance_outcomes_from_a_manifest_binding()
    {
        WithManifest(
            """
            {
              "protocolVersion": 1,
              "id": "generated.run",
              "name": "Generated program runner",
              "description": "Runs a generated program.",
              "command": "python",
              "inputs": [],
              "observationBindings": [
                {
                  "property": "acceptanceAssessment",
                  "subject": "generated-program-run",
                  "attribute": "stdout-acceptance",
                  "type": "string",
                  "required": false,
                  "acceptance": {
                    "criterionId": "stdout-matches",
                    "description": "Program stdout matches the explicitly requested value.",
                    "satisfiedValue": "passed",
                    "failedValue": "failed"
                  }
                }
              ]
            }
            """,
            tools =>
            {
                var binding = Assert.Single(Assert.Single(tools).Descriptor.ObservationBindings);
                var acceptance = Assert.IsType<ToolObservationAcceptance>(binding.Acceptance);

                Assert.False(binding.Required);
                Assert.Equal("stdout-matches", acceptance.CriterionId);
                Assert.Equal("passed", acceptance.SatisfiedValue);
                Assert.Equal("failed", acceptance.FailedValue);
            });
    }

    [Fact]
    public void Rejects_acceptance_outcomes_that_do_not_match_the_binding_value_type()
    {
        WithManifest(
            """
            {
              "protocolVersion": 1,
              "id": "generated.run",
              "name": "Generated program runner",
              "description": "Runs a generated program.",
              "command": "python",
              "inputs": [],
              "observationBindings": [
                {
                  "property": "acceptanceAssessment",
                  "subject": "generated-program-run",
                  "attribute": "stdout-acceptance",
                  "type": "string",
                  "acceptance": {
                    "criterionId": "stdout-matches",
                    "description": "Program stdout matches the explicitly requested value.",
                    "satisfiedValue": 1,
                    "failedValue": "failed"
                  }
                }
              ]
            }
            """,
            (_, error) => Assert.NotNull(error));
    }

    [Theory]
    [InlineData("object")]
    [InlineData("integer")]
    [InlineData("null")]
    public void Rejects_unsupported_observation_binding_types(string type)
    {
        var manifest = $$"""
            {
              "protocolVersion": 1,
              "id": "weather.lookup",
              "name": "Weather lookup",
              "description": "Returns current weather.",
              "command": "python",
              "inputs": [],
              "observationBindings": [
                {
                  "property": "temperature",
                  "subject": "outdoor-weather",
                  "attribute": "temperature-celsius",
                  "type": "{{type}}"
                }
              ]
            }
            """;

        WithManifest(manifest, (_, error) => Assert.NotNull(error));
    }

    [Fact]
    public void Rejects_duplicate_property_bindings()
    {
        WithManifest(
            """
            {
              "protocolVersion": 1,
              "id": "weather.lookup",
              "name": "Weather lookup",
              "description": "Returns current weather.",
              "command": "python",
              "inputs": [],
              "observationBindings": [
                {
                  "property": "temperature",
                  "subject": "outdoor-weather",
                  "attribute": "temperature-celsius",
                  "type": "number"
                },
                {
                  "property": "temperature",
                  "subject": "outdoor-weather",
                  "attribute": "temperature-fahrenheit",
                  "type": "number"
                }
              ]
            }
            """,
            (_, error) => Assert.NotNull(error));
    }

    private static void WithManifest(
        string content,
        Action<IReadOnlyList<Lattice.Core.Tools.ITool>> assertion)
    {
        WithManifest(content, (tools, error) =>
        {
            Assert.Null(error);
            assertion(tools);
        });
    }

    private static void WithManifest(
        string content,
        Action<IReadOnlyList<Lattice.Core.Tools.ITool>, string?> assertion)
    {
        var root = Path.Combine(Path.GetTempPath(), $"lattice-tool-test-{Guid.NewGuid():N}");
        var toolDirectory = Path.Combine(root, "weather");
        Directory.CreateDirectory(toolDirectory);

        try
        {
            File.WriteAllText(Path.Combine(toolDirectory, "tool.json"), content);
            var success = StdioToolProvider.TryDiscover(root, out var tools, out var error);

            if (error is null)
            {
                Assert.True(success);
            }
            else
            {
                Assert.False(success);
            }

            assertion(tools, error);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
