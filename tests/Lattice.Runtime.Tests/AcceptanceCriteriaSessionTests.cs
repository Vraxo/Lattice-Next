using System.Collections.Immutable;
using Lattice.Client;
using Lattice.Core.Tools;
using Lattice.Runtime;
using Xunit;

namespace Lattice.Runtime.Tests;

public sealed class AcceptanceCriteriaSessionTests
{
    [Fact]
    public async Task Verifies_only_when_every_required_criterion_has_fresh_mapped_evidence()
    {
        var client = new LatticeRuntimeClient();
        await using var session = await client.CreateSessionAsync(TestContext.Current.CancellationToken);
        var evidenceSession = Assert.IsAssignableFrom<ILatticeToolObservationEvidenceSession>(session);
        var request = new LatticeAcceptanceCriteriaRequest(
            [
                new LatticeAcceptanceCriterion("tests-pass", "The requested tests pass."),
                new LatticeAcceptanceCriterion("launches", "The application launches.")
            ],
            [
                Mapping("tests-pass", "client.test-results", "assessment", "passed"),
                Mapping("launches", "client.process", "status", "completed")
            ]);

        var configured = await session.SetAcceptanceCriteriaAsync(
            request,
            TestContext.Current.CancellationToken);

        Assert.True(configured.IsSuccess, configured.Error);

        await AddObservation(evidenceSession, "client.test-results", "assessment", "passed", "call-tests");
        var incomplete = await session.GetStatusAsync(TestContext.Current.CancellationToken);

        Assert.Equal("PartiallyVerified", incomplete.AcceptanceCriteriaEvaluation?.GoalStatus);
        Assert.Equal("Unverified", incomplete.AcceptanceCriteriaEvaluation?.Criteria[1].Status);

        await AddObservation(evidenceSession, "client.process", "status", "completed", "call-process");
        var complete = await session.GetStatusAsync(TestContext.Current.CancellationToken);

        Assert.Equal("Verified", complete.AcceptanceCriteriaEvaluation?.GoalStatus);
        Assert.All(
            complete.AcceptanceCriteriaEvaluation!.Criteria,
            criterion => Assert.Equal("Satisfied", criterion.Status));
        Assert.Equal("call-tests", complete.AcceptanceCriteriaEvaluation.Criteria[0].Evidence[0].ToolCallId);
        Assert.Equal("call-process", complete.AcceptanceCriteriaEvaluation.Criteria[1].Evidence[0].ToolCallId);
    }

    [Fact]
    public async Task A_passing_test_suite_does_not_verify_an_unrelated_application_criterion()
    {
        var client = new LatticeRuntimeClient();
        await using var session = await client.CreateSessionAsync(TestContext.Current.CancellationToken);
        var evidenceSession = Assert.IsAssignableFrom<ILatticeToolObservationEvidenceSession>(session);
        var configured = await session.SetAcceptanceCriteriaAsync(
            new LatticeAcceptanceCriteriaRequest(
                [
                    new LatticeAcceptanceCriterion("tests-pass", "The requested tests pass."),
                    new LatticeAcceptanceCriterion("renders", "The main screen renders.")
                ],
                [Mapping("tests-pass", "client.test-results", "assessment", "passed")]),
            TestContext.Current.CancellationToken);

        Assert.True(configured.IsSuccess, configured.Error);
        await AddObservation(evidenceSession, "client.test-results", "assessment", "passed", "call-tests");

        var status = await session.GetStatusAsync(TestContext.Current.CancellationToken);

        Assert.Equal("PartiallyVerified", status.AcceptanceCriteriaEvaluation?.GoalStatus);
        Assert.Equal("Satisfied", status.AcceptanceCriteriaEvaluation?.Criteria[0].Status);
        Assert.Equal("Unverified", status.AcceptanceCriteriaEvaluation?.Criteria[1].Status);
    }

    [Fact]
    public async Task Rejects_invalid_mappings_without_replacing_the_active_criteria()
    {
        var client = new LatticeRuntimeClient();
        await using var session = await client.CreateSessionAsync(TestContext.Current.CancellationToken);
        var valid = await session.SetAcceptanceCriteriaAsync(
            new LatticeAcceptanceCriteriaRequest(
                [new LatticeAcceptanceCriterion("launches", "The application launches.")],
                [Mapping("launches", "client.process", "status", "completed")]),
            TestContext.Current.CancellationToken);
        Assert.True(valid.IsSuccess, valid.Error);

        var invalid = await session.SetAcceptanceCriteriaAsync(
            new LatticeAcceptanceCriteriaRequest(
                [new LatticeAcceptanceCriterion("launches", "The application launches.")],
                [
                    new LatticeAcceptanceCriterionEvidenceMapping(
                        "unknown",
                        "client.process",
                        "status",
                        StringValue("completed"),
                        StringValue("failed"))
                ]),
            TestContext.Current.CancellationToken);

        Assert.False(invalid.IsSuccess);
        var status = await session.GetStatusAsync(TestContext.Current.CancellationToken);
        Assert.Equal("Unverified", status.AcceptanceCriteriaEvaluation?.Criteria[0].Status);
    }

    [Fact]
    public async Task Automatically_assesses_manifest_declared_acceptance_outcomes()
    {
        var client = new LatticeRuntimeClient();
        var acceptance = new ToolObservationAcceptance(
            "stdout-matches",
            "Program stdout matches the explicitly requested value.",
            "passed",
            "failed");

        await using (var notRequestedSession = await client.CreateSessionAsync(TestContext.Current.CancellationToken))
        {
            var evidenceSession = Assert.IsAssignableFrom<ILatticeToolObservationEvidenceSession>(notRequestedSession);
            await AddAcceptanceObservation(
                evidenceSession,
                acceptance,
                "not-requested",
                "call_not_requested");

            var status = await notRequestedSession.GetStatusAsync(TestContext.Current.CancellationToken);
            Assert.Null(status.AcceptanceCriteriaEvaluation);
        }

        await using var session = await client.CreateSessionAsync(TestContext.Current.CancellationToken);
        var sessionWithEvidence = Assert.IsAssignableFrom<ILatticeToolObservationEvidenceSession>(session);
        await AddAcceptanceObservation(
            sessionWithEvidence,
            acceptance,
            "passed",
            "call_passed");

        var verified = await session.GetStatusAsync(TestContext.Current.CancellationToken);

        Assert.Equal("Verified", verified.AcceptanceCriteriaEvaluation?.GoalStatus);
        var criterion = Assert.Single(verified.AcceptanceCriteriaEvaluation!.Criteria);
        Assert.Equal("lattice_run_generated_program:stdout-matches", criterion.Id);
        Assert.Equal("Satisfied", criterion.Status);
        Assert.Equal("call_passed", criterion.Evidence[0].ToolCallId);
    }

    private static async Task AddAcceptanceObservation(
        ILatticeToolObservationEvidenceSession session,
        ToolObservationAcceptance acceptance,
        string value,
        string callId)
    {
        var descriptor = new ToolDescriptor(
            "lattice_run_generated_program",
            "Generated program runner",
            "Runs a generated program.",
            [],
            ObservationBindings:
            [
                new ToolObservationBinding(
                    "acceptanceAssessment",
                    "generated-program-run",
                    "stdout-acceptance",
                    ToolObservationValueType.String,
                    Required: false,
                    Acceptance: acceptance)
            ]);
        var observation = new ToolObservation(
            "lattice_run_generated_program",
            $"""{"acceptanceAssessment":"{{value}}"}""",
            callId,
            "lattice_run_generated_program");

        Assert.True(ToolObservationEvidenceParser.TryCreateBound(
            observation,
            descriptor,
            out var evidence));
        foreach (var item in evidence)
        {
            await session.AddToolObservationEvidenceAsync(
                item,
                TestContext.Current.CancellationToken);
        }
    }

    private static LatticeAcceptanceCriterionEvidenceMapping Mapping(
        string criterionId,
        string toolId,
        string attribute,
        string satisfiedValue) =>
        new(
            criterionId,
            toolId,
            attribute,
            StringValue(satisfiedValue),
            StringValue("failed"),
            StringValue("partial"));

    private static LatticeAcceptanceCriterionValue StringValue(string value) =>
        new(LatticeAcceptanceCriterionValueKind.String, Text: value);

    private static async Task AddObservation(
        ILatticeToolObservationEvidenceSession session,
        string toolId,
        string attribute,
        string value,
        string callId)
    {
        var descriptor = new ToolDescriptor(
            toolId,
            toolId,
            "Test observation source.",
            ImmutableArray<ToolInputDescriptor>.Empty,
            ObservationBindings:
            [
                new ToolObservationBinding(
                    attribute,
                    "application",
                    attribute,
                    ToolObservationValueType.String,
                    900)
            ]);
        var observation = new ToolObservation(
            toolId,
            $$"""{"{{attribute}}":"{{value}}"}""",
            callId,
            toolId);

        Assert.True(ToolObservationEvidenceParser.TryCreateBound(
            observation,
            descriptor,
            out var evidence));
        await session.AddToolObservationEvidenceAsync(
            evidence,
            TestContext.Current.CancellationToken);
    }
}
