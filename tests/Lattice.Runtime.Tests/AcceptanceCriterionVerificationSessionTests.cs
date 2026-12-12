using Lattice.Client;
using Lattice.Core.Verification;
using Lattice.Runtime;
using Xunit;

namespace Lattice.Runtime.Tests;

public sealed class AcceptanceCriterionVerificationSessionTests
{
    [Theory]
    [InlineData(VerificationResultOutcome.Satisfied, "Verified", "Satisfied", true)]
    [InlineData(VerificationResultOutcome.Failed, "Failed", "Failed", true)]
    [InlineData(VerificationResultOutcome.Partial, "PartiallyVerified", "PartiallySatisfied", true)]
    [InlineData(VerificationResultOutcome.Inconclusive, "Unverified", "Unverified", false)]
    public async Task Applies_verifier_outcomes_only_to_the_exact_typed_criterion(
        VerificationResultOutcome outcome,
        string expectedGoalStatus,
        string expectedCriterionStatus,
        bool hasEvidence)
    {
        var client = new LatticeRuntimeClient();
        await using var session = await client.CreateSessionAsync(TestContext.Current.CancellationToken);
        await ConfigureCriteria(session, AcceptanceCriterionKind.TestSuite);
        var verificationSession = Assert.IsAssignableFrom<ILatticeAcceptanceCriterionVerificationSession>(session);

        var added = await verificationSession.AddAcceptanceCriterionVerificationResultsAsync(
            [CreateResult(outcome)],
            TestContext.Current.CancellationToken);

        Assert.True(added.IsSuccess, added.Error);
        var status = await session.GetStatusAsync(TestContext.Current.CancellationToken);
        var evaluation = Assert.IsType<LatticeAcceptanceCriteriaEvaluation>(
            status.AcceptanceCriteriaEvaluation);
        var criterion = Assert.Single(evaluation.Criteria);

        Assert.Equal(expectedGoalStatus, evaluation.GoalStatus);
        Assert.Equal(expectedCriterionStatus, criterion.Status);
        Assert.Equal(hasEvidence, !criterion.Evidence.IsEmpty);
        var claim = Assert.Single(evaluation.VerificationResults);
        Assert.Equal("test-suite", claim.CriterionKind);
        Assert.Equal("tests-pass", claim.CriterionId);
        Assert.Equal("test-suite-summary", claim.VerifierId);
    }

    [Fact]
    public async Task Rejects_claims_for_unknown_criteria_or_mismatched_criterion_kinds()
    {
        var client = new LatticeRuntimeClient();
        await using var session = await client.CreateSessionAsync(TestContext.Current.CancellationToken);
        await ConfigureCriteria(session, AcceptanceCriterionKind.Sorting);
        var verificationSession = Assert.IsAssignableFrom<ILatticeAcceptanceCriterionVerificationSession>(session);

        var unknown = await verificationSession.AddAcceptanceCriterionVerificationResultsAsync(
            [CreateResult(VerificationResultOutcome.Satisfied, criterionId: "unknown", criterionKind: AcceptanceCriterionKind.Sorting)],
            TestContext.Current.CancellationToken);
        var mismatchedKind = await verificationSession.AddAcceptanceCriterionVerificationResultsAsync(
            [CreateResult(VerificationResultOutcome.Satisfied, criterionKind: AcceptanceCriterionKind.TestSuite)],
            TestContext.Current.CancellationToken);
        var incompatibleResultKind = await verificationSession.AddAcceptanceCriterionVerificationResultsAsync(
            [CreateResult(
                VerificationResultOutcome.Satisfied,
                criterionKind: AcceptanceCriterionKind.Sorting,
                resultKind: VerificationResultKind.TestSuite)],
            TestContext.Current.CancellationToken);

        Assert.False(unknown.IsSuccess);
        Assert.False(mismatchedKind.IsSuccess);
        Assert.False(incompatibleResultKind.IsSuccess);
        var evaluation = (await session.GetStatusAsync(TestContext.Current.CancellationToken))
            .AcceptanceCriteriaEvaluation!;
        Assert.Equal("Unverified", evaluation.GoalStatus);
        Assert.Equal("Unverified", Assert.Single(evaluation.Criteria).Status);
        Assert.Empty(evaluation.VerificationResults);
    }

    [Fact]
    public async Task Conflicting_verifiers_produce_a_conflicting_criterion()
    {
        var client = new LatticeRuntimeClient();
        await using var session = await client.CreateSessionAsync(TestContext.Current.CancellationToken);
        await ConfigureCriteria(session, AcceptanceCriterionKind.TestSuite);
        var verificationSession = Assert.IsAssignableFrom<ILatticeAcceptanceCriterionVerificationSession>(session);

        var added = await verificationSession.AddAcceptanceCriterionVerificationResultsAsync(
            [
                CreateResult(VerificationResultOutcome.Satisfied),
                CreateResult(
                    VerificationResultOutcome.Failed,
                    toolId: "second.test-suite.verifier",
                    toolCallId: "call-second")
            ],
            TestContext.Current.CancellationToken);

        Assert.True(added.IsSuccess, added.Error);
        var evaluation = (await session.GetStatusAsync(TestContext.Current.CancellationToken))
            .AcceptanceCriteriaEvaluation!;
        Assert.Equal("Conflicting", Assert.Single(evaluation.Criteria).Status);
        Assert.Equal("Unverified", evaluation.GoalStatus);
        Assert.Equal(2, evaluation.VerificationResults.Length);
        Assert.Equal(2, evaluation.Criteria[0].Evidence.Length);
    }

    [Fact]
    public async Task Repeated_runs_from_the_same_verifier_are_kept_as_distinct_evidence()
    {
        var client = new LatticeRuntimeClient();
        await using var session = await client.CreateSessionAsync(TestContext.Current.CancellationToken);
        await ConfigureCriteria(session, AcceptanceCriterionKind.TestSuite);
        var verificationSession = Assert.IsAssignableFrom<ILatticeAcceptanceCriterionVerificationSession>(session);

        var first = CreateResult(VerificationResultOutcome.Satisfied, toolCallId: "call-first");
        var second = CreateResult(
            VerificationResultOutcome.Failed,
            toolCallId: "call-second");

        var firstAdded = await verificationSession.AddAcceptanceCriterionVerificationResultsAsync(
            [first],
            TestContext.Current.CancellationToken);
        var secondAdded = await verificationSession.AddAcceptanceCriterionVerificationResultsAsync(
            [second],
            TestContext.Current.CancellationToken);

        Assert.True(firstAdded.IsSuccess, firstAdded.Error);
        Assert.True(secondAdded.IsSuccess, secondAdded.Error);
        var evaluation = (await session.GetStatusAsync(TestContext.Current.CancellationToken))
            .AcceptanceCriteriaEvaluation!;
        var criterion = Assert.Single(evaluation.Criteria);

        Assert.Equal("Conflicting", criterion.Status);
        Assert.Equal("Unverified", evaluation.GoalStatus);
        Assert.Equal(2, criterion.Evidence.Length);
        Assert.All(criterion.Evidence, evidence =>
        {
            Assert.Equal("test-suite-summary", evidence.VerifierId);
            Assert.Equal("TestSuite", evidence.ResultKind);
        });
        Assert.Equal(2, evaluation.VerificationResults.Length);
    }

    [Fact]
    public async Task Fresh_repeated_run_supersedes_stale_evidence_but_retains_claim_history()
    {
        var client = new LatticeRuntimeClient();
        await using var session = await client.CreateSessionAsync(TestContext.Current.CancellationToken);
        await ConfigureCriteria(session, AcceptanceCriterionKind.TestSuite);
        var verificationSession = Assert.IsAssignableFrom<ILatticeAcceptanceCriterionVerificationSession>(session);

        var staleObservedAt = DateTimeOffset.UtcNow.AddMinutes(-10);
        var stale = CreateResult(
            VerificationResultOutcome.Failed,
            toolCallId: "call-stale",
            observedAt: staleObservedAt,
            freshUntil: staleObservedAt.AddMinutes(2));
        var freshObservedAt = DateTimeOffset.UtcNow;
        var fresh = CreateResult(
            VerificationResultOutcome.Satisfied,
            toolCallId: "call-fresh",
            observedAt: freshObservedAt,
            freshUntil: freshObservedAt.AddMinutes(5));

        var staleAdded = await verificationSession.AddAcceptanceCriterionVerificationResultsAsync(
            [stale],
            TestContext.Current.CancellationToken);
        var freshAdded = await verificationSession.AddAcceptanceCriterionVerificationResultsAsync(
            [fresh],
            TestContext.Current.CancellationToken);

        Assert.True(staleAdded.IsSuccess, staleAdded.Error);
        Assert.True(freshAdded.IsSuccess, freshAdded.Error);
        var evaluation = (await session.GetStatusAsync(TestContext.Current.CancellationToken))
            .AcceptanceCriteriaEvaluation!;
        var criterion = Assert.Single(evaluation.Criteria);

        Assert.Equal("Satisfied", criterion.Status);
        Assert.Equal("Verified", evaluation.GoalStatus);
        Assert.Equal("call-fresh", Assert.Single(criterion.Evidence).ToolCallId);
        Assert.Equal(2, evaluation.VerificationResults.Length);
    }

    [Fact]
    public async Task Expired_verifier_evidence_is_stale_and_does_not_verify_the_goal()
    {
        var client = new LatticeRuntimeClient();
        await using var session = await client.CreateSessionAsync(TestContext.Current.CancellationToken);
        await ConfigureCriteria(session, AcceptanceCriterionKind.TestSuite);
        var verificationSession = Assert.IsAssignableFrom<ILatticeAcceptanceCriterionVerificationSession>(session);

        var observedAt = DateTimeOffset.UtcNow.AddMinutes(-10);
        var added = await verificationSession.AddAcceptanceCriterionVerificationResultsAsync(
            [CreateResult(
                VerificationResultOutcome.Satisfied,
                observedAt: observedAt,
                freshUntil: observedAt.AddMinutes(2))],
            TestContext.Current.CancellationToken);

        Assert.True(added.IsSuccess, added.Error);
        var evaluation = (await session.GetStatusAsync(TestContext.Current.CancellationToken))
            .AcceptanceCriteriaEvaluation!;
        Assert.Equal("Unverified", evaluation.GoalStatus);
        Assert.Equal("Stale", Assert.Single(evaluation.Criteria).Status);
    }

    private static async Task ConfigureCriteria(
        ILatticeSession session,
        AcceptanceCriterionKind kind)
    {
        var configured = await session.SetAcceptanceCriteriaAsync(
            new LatticeAcceptanceCriteriaRequest(
                [new LatticeAcceptanceCriterion(
                    "tests-pass",
                    "The requested verifier claim is accepted.",
                    Kind: AcceptanceCriterionKindParser.ToContractValue(kind))],
                []),
            TestContext.Current.CancellationToken);

        Assert.True(configured.IsSuccess, configured.Error);
    }

    private static AcceptanceCriterionVerificationResult CreateResult(
        VerificationResultOutcome outcome,
        string criterionId = "tests-pass",
        AcceptanceCriterionKind criterionKind = AcceptanceCriterionKind.TestSuite,
        string toolId = "test-suite.verifier",
        string toolCallId = "call-test-suite",
        DateTimeOffset? observedAt = null,
        DateTimeOffset? freshUntil = null,
        VerificationResultKind resultKind = VerificationResultKind.TestSuite)
    {
        var timestamp = observedAt ?? DateTimeOffset.UtcNow;
        return new AcceptanceCriterionVerificationResult(
            criterionId,
            "test-suite-summary",
            resultKind,
            outcome,
            toolId,
            toolCallId,
            timestamp,
            freshUntil ?? timestamp.AddMinutes(5))
        {
            CriterionKind = criterionKind
        };
    }
}
