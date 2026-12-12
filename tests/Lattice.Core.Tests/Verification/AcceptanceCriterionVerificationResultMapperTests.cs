using System.Collections.Immutable;
using Lattice.Core.Verification;
using Xunit;

namespace Lattice.Core.Tests.Verification;

public sealed class AcceptanceCriterionVerificationResultMapperTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Maps_only_compatible_exact_criterion_claims_and_preserves_verifier_provenance()
    {
        var criteria = ImmutableArray.Create(
            new AcceptanceCriterion("moves", "The paddle moves.", Kind: AcceptanceCriterionKind.Movement));
        var result = Result(
            "moves",
            VerificationResultKind.ApplicationBehavior,
            AcceptanceCriterionKind.Movement,
            "call-movement");

        Assert.True(AcceptanceCriterionVerificationResultMapper.TryMap(
            criteria, [result], Now, out var evidence, out var error), error);

        var mapped = Assert.Single(evidence);
        Assert.Equal("moves", mapped.CriterionId);
        Assert.Equal("application-behavior.verifier", mapped.ToolId);
        Assert.Equal("call-movement", mapped.ToolCallId);
        Assert.Equal("app-behavior-summary", mapped.VerifierId);
        Assert.Equal(VerificationResultKind.ApplicationBehavior, mapped.ResultKind);
        Assert.Equal(AcceptanceCriterionEvidenceOutcome.Satisfied, mapped.Outcome);
    }

    [Fact]
    public void Rejects_incompatible_result_kind_even_when_criterion_id_and_kind_match()
    {
        var criteria = ImmutableArray.Create(
            new AcceptanceCriterion("sorts", "Values are sorted.", Kind: AcceptanceCriterionKind.Sorting));
        var result = Result(
            "sorts",
            VerificationResultKind.TestSuite,
            AcceptanceCriterionKind.Sorting,
            "call-sorting");

        Assert.False(AcceptanceCriterionVerificationResultMapper.TryMap(
            criteria, [result], Now, out var evidence, out _));
        Assert.Empty(evidence);
    }

    [Fact]
    public void Retains_distinct_runs_and_rejects_duplicate_claims_from_one_tool_call()
    {
        var criteria = ImmutableArray.Create(
            new AcceptanceCriterion("tests-pass", "The test suite passes.", Kind: AcceptanceCriterionKind.TestSuite));
        var first = Result(
            "tests-pass",
            VerificationResultKind.TestSuite,
            AcceptanceCriterionKind.TestSuite,
            "call-one");
        var second = first with
        {
            Outcome = VerificationResultOutcome.Failed,
            ToolCallId = "call-two"
        };

        Assert.True(AcceptanceCriterionVerificationResultMapper.TryMap(
            criteria, [first, second], Now, out var evidence, out var error), error);
        Assert.Equal(2, evidence.Length);

        var duplicate = second with { ToolCallId = first.ToolCallId, VerifierId = "another-verifier" };
        Assert.False(AcceptanceCriterionVerificationResultMapper.TryMap(
            criteria, [first, duplicate], Now, out evidence, out _));
        Assert.Empty(evidence);
    }

    [Fact]
    public void Inconclusive_claims_remain_unmapped_observations()
    {
        var criteria = ImmutableArray.Create(
            new AcceptanceCriterion("tests-pass", "The test suite passes.", Kind: AcceptanceCriterionKind.TestSuite));
        var inconclusive = Result(
            "tests-pass",
            VerificationResultKind.TestSuite,
            AcceptanceCriterionKind.TestSuite,
            "call-inconclusive") with
        {
            Outcome = VerificationResultOutcome.Inconclusive
        };

        Assert.True(AcceptanceCriterionVerificationResultMapper.TryMap(
            criteria, [inconclusive], Now, out var evidence, out var error), error);
        Assert.Empty(evidence);
    }

    private static AcceptanceCriterionVerificationResult Result(
        string criterionId,
        VerificationResultKind resultKind,
        AcceptanceCriterionKind criterionKind,
        string toolCallId) =>
        new(
            criterionId,
            resultKind == VerificationResultKind.ApplicationBehavior
                ? "app-behavior-summary"
                : "test-suite-summary",
            resultKind,
            VerificationResultOutcome.Satisfied,
            resultKind == VerificationResultKind.ApplicationBehavior
                ? "application-behavior.verifier"
                : "test-suite.verifier",
            toolCallId,
            Now.AddMinutes(-1),
            Now.AddMinutes(5))
        {
            CriterionKind = criterionKind
        };
}
