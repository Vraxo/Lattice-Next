using System.Collections.Immutable;
using Lattice.Client;
using Lattice.Core.Tools;
using Lattice.Runtime;
using Xunit;

namespace Lattice.Runtime.Tests;

public sealed class ToolObservationEvidenceAccessTests
{
    [Fact]
    public async Task Retains_fresh_mapped_observations_without_an_active_objective()
    {
        var client = new LatticeRuntimeClient();
        await using var session = await client.CreateSessionAsync(TestContext.Current.CancellationToken);
        var evidenceSession = Assert.IsAssignableFrom<ILatticeToolObservationEvidenceSession>(session);
        var statusBefore = await session.GetStatusAsync(TestContext.Current.CancellationToken);
        var descriptor = new ToolDescriptor(
            "park.lookup",
            "Park lookup",
            "Returns a park's transport mode.",
            ImmutableArray<ToolInputDescriptor>.Empty,
            ObservationBindings:
            [
                new ToolObservationBinding(
                    "mode",
                    "Quiet Park",
                    "transport-mode",
                    ToolObservationValueType.String,
                    900)
            ]);
        var observation = new ToolObservation(
            "park.lookup",
            """{"mode":"walking"}""",
            "call_park_1",
            "lookup_park");

        Assert.True(ToolObservationEvidenceParser.TryCreateBound(
            observation,
            descriptor,
            out var evidence));
        await evidenceSession.AddToolObservationEvidenceAsync(
            evidence,
            TestContext.Current.CancellationToken);

        var retrieved = await evidenceSession.GetToolObservationEvidenceAsync(
            "Quiet Park",
            "transport-mode",
            TestContext.Current.CancellationToken);

        var item = Assert.Single(retrieved);
        Assert.Equal("Quiet Park", item.Subject);
        Assert.Equal("transport-mode", item.AttributeName);
        Assert.Equal("walking", item.Value);
        Assert.Equal("park.lookup", item.ToolId);
        Assert.Equal("call_park_1", item.ToolCallId);
        Assert.Equal("lookup_park", item.FunctionName);
        Assert.Equal("call_park_1", item.Source.SourceId);
        Assert.Equal(Lattice.Core.Reasoning.KnowledgeSourceKind.ExternalObservation, item.Source.Kind);
        Assert.True(item.FreshUntil > DateTimeOffset.UtcNow);

        var otherSubject = await evidenceSession.GetToolObservationEvidenceAsync(
            "Different Park",
            "transport-mode",
            TestContext.Current.CancellationToken);
        Assert.Empty(otherSubject);

        var otherAttribute = await evidenceSession.GetToolObservationEvidenceAsync(
            "Quiet Park",
            "opening-hours",
            TestContext.Current.CancellationToken);
        Assert.Empty(otherAttribute);

        var answer = await evidenceSession.AnswerToolObservationQuestionAsync(
            "Quiet Park",
            "transport-mode",
            TestContext.Current.CancellationToken);
        Assert.Equal(LatticeToolObservationAnswerStatus.Answered, answer.Status);
        Assert.Equal("walking", answer.Value);
        Assert.Equal("call_park_1", Assert.Single(answer.Evidence).ToolCallId);

        var statusAfter = await session.GetStatusAsync(TestContext.Current.CancellationToken);
        Assert.Equal(statusBefore.FactCount, statusAfter.FactCount);
        Assert.Equal(statusBefore.RuleCount, statusAfter.RuleCount);
    }

    [Fact]
    public async Task Reports_conflicting_current_observations_as_ambiguous()
    {
        var client = new LatticeRuntimeClient();
        await using var session = await client.CreateSessionAsync(TestContext.Current.CancellationToken);
        var evidenceSession = Assert.IsAssignableFrom<ILatticeToolObservationEvidenceSession>(session);
        var descriptor = new ToolDescriptor(
            "park.lookup",
            "Park lookup",
            "Returns a park's transport mode.",
            ImmutableArray<ToolInputDescriptor>.Empty,
            ObservationBindings:
            [
                new ToolObservationBinding(
                    "mode",
                    "Quiet Park",
                    "transport-mode",
                    ToolObservationValueType.String,
                    900)
            ]);

        foreach (var (value, callId) in new[] { ("walking", "call_1"), ("cycling", "call_2") })
        {
            var observation = new ToolObservation(
                "park.lookup",
                "{\"mode\":\"" + value + "\"}",
                callId,
                "lookup_park");
            Assert.True(ToolObservationEvidenceParser.TryCreateBound(
                observation,
                descriptor,
                out var evidence));
            await evidenceSession.AddToolObservationEvidenceAsync(
                evidence,
                TestContext.Current.CancellationToken);
        }

        var answer = await evidenceSession.AnswerToolObservationQuestionAsync(
            "Quiet Park",
            "transport-mode",
            TestContext.Current.CancellationToken);

        Assert.Equal(LatticeToolObservationAnswerStatus.Ambiguous, answer.Status);
        Assert.Null(answer.Value);
        Assert.Equal(2, answer.Evidence.Length);

        var unavailable = await evidenceSession.AnswerToolObservationQuestionAsync(
            "Other Park",
            "transport-mode",
            TestContext.Current.CancellationToken);
        Assert.Equal(LatticeToolObservationAnswerStatus.Unavailable, unavailable.Status);
        Assert.Empty(unavailable.Evidence);
    }
}
