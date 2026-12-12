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

    [Fact]
    public void Discovers_declared_verifier_capabilities()
    {
        WithManifest(
            """
            {
              "protocolVersion": 1,
              "id": "test-suite.verifier",
              "name": "Test suite verifier",
              "description": "Reports one bounded test-suite claim.",
              "command": "python",
              "inputs": [],
              "verificationCapabilities": [
                {
                  "id": "test-suite-summary",
                  "resultKind": "test-suite",
                  "criterionKinds": ["test-suite"],
                  "criterionIdProperty": "criterionId",
                  "outcomeProperty": "outcome",
                  "freshnessSeconds": 900
                }
              ]
            }
            """,
            tools =>
            {
                var capability = Assert.Single(Assert.Single(tools).Descriptor.VerificationCapabilities);
                Assert.Equal("test-suite-summary", capability.Id);
                Assert.Equal(Lattice.Core.Verification.VerificationResultKind.TestSuite, capability.ResultKind);
                Assert.Equal(
                    Lattice.Core.Verification.AcceptanceCriterionKind.TestSuite,
                    Assert.Single(capability.CriterionKinds));
                Assert.Equal("criterionId", capability.CriterionIdProperty);
                Assert.Equal("outcome", capability.OutcomeProperty);
                Assert.Equal(900, capability.FreshnessSeconds);
            });
    }

    [Fact]
    public void Accepts_application_behavior_verifiers_for_specific_behavior_criteria()
    {
        WithManifest(
            """
            {
              "protocolVersion": 1,
              "id": "movement.verifier",
              "name": "Movement verifier",
              "description": "Reports observed application movement behavior.",
              "command": "python",
              "inputs": [],
              "verificationCapabilities": [
                {
                  "id": "movement-check",
                  "resultKind": "application-behavior",
                  "criterionKinds": ["movement", "collision"],
                  "criterionIdProperty": "criterionId",
                  "outcomeProperty": "outcome"
                }
              ]
            }
            """,
            tools =>
            {
                var capability = Assert.Single(Assert.Single(tools).Descriptor.VerificationCapabilities);
                Assert.Equal(Lattice.Core.Verification.VerificationResultKind.ApplicationBehavior, capability.ResultKind);
                Assert.Equal(
                    [Lattice.Core.Verification.AcceptanceCriterionKind.Movement,
                     Lattice.Core.Verification.AcceptanceCriterionKind.Collision],
                    capability.CriterionKinds);
            });
    }

    [Theory]
    [InlineData("unknown", "[\"test-suite\"]")]
    [InlineData("test-suite", "[\"unknown\"]")]
    [InlineData("test-suite", "[]")]
    [InlineData("test-suite", "[\"sorting\"]")]
    public void Rejects_unsupported_or_empty_verifier_declarations(
        string resultKind,
        string criterionKinds)
    {
        var manifest = $$"""
            {
              "protocolVersion": 1,
              "id": "test-suite.verifier",
              "name": "Test suite verifier",
              "description": "Reports one bounded test-suite claim.",
              "command": "python",
              "inputs": [],
              "verificationCapabilities": [
                {
                  "id": "test-suite-summary",
                  "resultKind": "{{resultKind}}",
                  "criterionKinds": {{criterionKinds}},
                  "criterionIdProperty": "criterionId",
                  "outcomeProperty": "outcome"
                }
              ]
            }
            """;

        WithManifest(manifest, (_, error) => Assert.NotNull(error));
    }

    [Fact]
    public void Rejects_duplicate_verifier_ids_and_ambiguous_result_properties()
    {
        WithManifest(
            """
            {
              "protocolVersion": 1,
              "id": "test-suite.verifier",
              "name": "Test suite verifier",
              "description": "Reports test-suite claims.",
              "command": "python",
              "inputs": [],
              "verificationCapabilities": [
                {
                  "id": "same",
                  "resultKind": "test-suite",
                  "criterionKinds": ["test-suite"],
                  "criterionIdProperty": "criterionId",
                  "outcomeProperty": "outcome"
                },
                {
                  "id": "same",
                  "resultKind": "application-behavior",
                  "criterionKinds": ["sorting"],
                  "criterionIdProperty": "criterionId",
                  "outcomeProperty": "outcome"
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
