using Lattice.Core.Reasoning;
using Lattice.Core.Tools;
using Lattice.Core.Verification;
using Xunit;

namespace Lattice.Core.Tests.Verification;

public sealed class AcceptanceCriterionEvidenceMapperTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Maps_only_exact_tool_and_typed_attribute_values_to_the_declared_criterion()
    {
        var criteria = new[]
        {
            new AcceptanceCriterion("launches", "The application launches.")
        };
        var mappings = new[]
        {
            new AcceptanceCriterionEvidenceMapping(
                "launches",
                "process-check",
                "status",
                "completed",
                "failed",
                "partial")
        };

        var result = new AcceptanceCriterionEvidenceMapper().Map(
            criteria,
            mappings,
            [
                Observation("process-check", "status", "completed", "call-1"),
                Observation("other-tool", "status", "completed", "call-2"),
                Observation("process-check", "status", "unknown", "call-3"),
                Observation("process-check", "exitCode", 0m, "call-4")
            ],
            Now);

        var evidence = Assert.Single(result);
        Assert.Equal("launches", evidence.CriterionId);
        Assert.Equal("process-check", evidence.ToolId);
        Assert.Equal("call-1", evidence.ToolCallId);
        Assert.Equal(AcceptanceCriterionEvidenceOutcome.Satisfied, evidence.Outcome);
        Assert.Equal(Now.AddMinutes(-1), evidence.ObservedAt);
        Assert.Equal(Now.AddMinutes(4), evidence.FreshUntil);
    }

    [Theory]
    [InlineData("failed", AcceptanceCriterionEvidenceOutcome.Failed)]
    [InlineData("partial", AcceptanceCriterionEvidenceOutcome.Partial)]
    public void Maps_explicit_failure_and_partial_values(string value, AcceptanceCriterionEvidenceOutcome expected)
    {
        var result = new AcceptanceCriterionEvidenceMapper().Map(
            [new AcceptanceCriterion("launches", "The application launches.")],
            [
                new AcceptanceCriterionEvidenceMapping(
                    "launches", "process-check", "status", "completed", "failed", "partial")
            ],
            [Observation("process-check", "status", value, "call-1")],
            Now);

        Assert.Equal(expected, Assert.Single(result).Outcome);
    }

    [Fact]
    public void Ignores_stale_future_or_unprovenanced_observations()
    {
        var result = new AcceptanceCriterionEvidenceMapper().Map(
            [new AcceptanceCriterion("launches", "The application launches.")],
            [
                new AcceptanceCriterionEvidenceMapping(
                    "launches", "process-check", "status", "completed", "failed")
            ],
            [
                Observation("process-check", "status", "completed", "stale") with
                {
                    FreshUntil = Now
                },
                Observation("process-check", "status", "completed", "future") with
                {
                    RetrievedAt = Now.AddSeconds(1)
                },
                Observation("process-check", "status", "completed", "") 
            ],
            Now);

        Assert.Empty(result);
    }

    [Fact]
    public void Rejects_mapping_to_unknown_criteria_or_ambiguous_values()
    {
        var criteria = new[] { new AcceptanceCriterion("launches", "The application launches.") };

        Assert.Throws<ArgumentException>(() =>
        {
            _ = new AcceptanceCriterionEvidenceMapper().Map(
            criteria,
            [
                new AcceptanceCriterionEvidenceMapping(
                    "unknown", "process-check", "status", "completed", "failed")
            ],
            Array.Empty<ToolObservationSemanticEvidence>(),
            Now);
        });

        Assert.Throws<ArgumentException>(() =>
        {
            _ = new AcceptanceCriterionEvidenceMapper().Map(
            criteria,
            [
                new AcceptanceCriterionEvidenceMapping(
                    "launches", "process-check", "status", "completed", "completed")
            ],
            Array.Empty<ToolObservationSemanticEvidence>(),
            Now);
        });
    }

    private static ToolObservationSemanticEvidence Observation(
        string toolId,
        string attribute,
        object value,
        string callId) =>
        new(
            "application",
            attribute,
            value,
            Now.AddMinutes(-1),
            Now.AddMinutes(4),
            new KnowledgeSource(
                KnowledgeSourceKind.ExternalObservation,
                "A typed value returned by a client tool.",
                SourceId: callId),
            toolId,
            callId,
            toolId);
}
