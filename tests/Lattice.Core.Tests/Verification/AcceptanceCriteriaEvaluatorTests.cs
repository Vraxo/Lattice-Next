using Lattice.Core.Verification;
using Xunit;

namespace Lattice.Core.Tests.Verification;

public sealed class AcceptanceCriteriaEvaluatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);
    private readonly AcceptanceCriteriaEvaluator evaluator = new();

    [Fact]
    public void Verifies_goal_only_when_every_required_criterion_has_fresh_satisfied_evidence()
    {
        var criteria = new[]
        {
            new AcceptanceCriterion("launches", "The application launches."),
            new AcceptanceCriterion("renders", "The main screen renders.")
        };

        var result = evaluator.Evaluate(criteria,
        [
            Evidence("launches", AcceptanceCriterionEvidenceOutcome.Satisfied),
            Evidence("renders", AcceptanceCriterionEvidenceOutcome.Satisfied)
        ], Now);

        Assert.Equal(AcceptanceGoalStatus.Verified, result.GoalStatus);
        Assert.All(result.Criteria, item => Assert.Equal(AcceptanceCriterionStatus.Satisfied, item.Status));
    }

    [Fact]
    public void Keeps_goal_unverified_when_any_required_criterion_has_no_evidence()
    {
        var result = evaluator.Evaluate(
        [
            new AcceptanceCriterion("launches", "The application launches."),
            new AcceptanceCriterion("renders", "The main screen renders.")
        ],
        [Evidence("launches", AcceptanceCriterionEvidenceOutcome.Satisfied)],
        Now);

        Assert.Equal(AcceptanceGoalStatus.PartiallyVerified, result.GoalStatus);
        Assert.Equal(AcceptanceCriterionStatus.Unverified, result.Criteria[1].Status);
    }

    [Fact]
    public void Does_not_verify_from_stale_or_future_evidence()
    {
        var stale = Evidence("launches", AcceptanceCriterionEvidenceOutcome.Satisfied) with
        {
            FreshUntil = Now
        };
        var future = Evidence("renders", AcceptanceCriterionEvidenceOutcome.Satisfied) with
        {
            ObservedAt = Now.AddSeconds(1)
        };

        var result = evaluator.Evaluate(
        [
            new AcceptanceCriterion("launches", "The application launches."),
            new AcceptanceCriterion("renders", "The main screen renders.")
        ],
        [stale, future],
        Now);

        Assert.Equal(AcceptanceGoalStatus.Unverified, result.GoalStatus);
        Assert.Equal(AcceptanceCriterionStatus.Stale, result.Criteria[0].Status);
        Assert.Equal(AcceptanceCriterionStatus.Unverified, result.Criteria[1].Status);
    }

    [Fact]
    public void Reports_conflicting_fresh_evidence_instead_of_choosing_a_result()
    {
        var result = evaluator.Evaluate(
            [new AcceptanceCriterion("renders", "The main screen renders.")],
            [
                Evidence("renders", AcceptanceCriterionEvidenceOutcome.Satisfied),
                Evidence("renders", AcceptanceCriterionEvidenceOutcome.Failed, "call-2")
            ],
            Now);

        Assert.Equal(AcceptanceGoalStatus.Unverified, result.GoalStatus);
        Assert.Equal(AcceptanceCriterionStatus.Conflicting, Assert.Single(result.Criteria).Status);
    }

    [Fact]
    public void A_failed_required_criterion_fails_the_goal_even_if_another_passes()
    {
        var result = evaluator.Evaluate(
        [
            new AcceptanceCriterion("launches", "The application launches."),
            new AcceptanceCriterion("renders", "The main screen renders.")
        ],
        [
            Evidence("launches", AcceptanceCriterionEvidenceOutcome.Satisfied),
            Evidence("renders", AcceptanceCriterionEvidenceOutcome.Failed)
        ],
        Now);

        Assert.Equal(AcceptanceGoalStatus.Failed, result.GoalStatus);
    }

    [Fact]
    public void Ignores_failed_optional_criteria_when_aggregating_required_goal()
    {
        var result = evaluator.Evaluate(
        [
            new AcceptanceCriterion("launches", "The application launches."),
            new AcceptanceCriterion("polished", "The animation is polished.", IsRequired: false)
        ],
        [
            Evidence("launches", AcceptanceCriterionEvidenceOutcome.Satisfied),
            Evidence("polished", AcceptanceCriterionEvidenceOutcome.Failed)
        ],
        Now);

        Assert.Equal(AcceptanceGoalStatus.Verified, result.GoalStatus);
    }

    [Fact]
    public void Rejects_evidence_without_tool_call_provenance_or_for_unknown_criteria()
    {
        Assert.Throws<ArgumentException>(() => evaluator.Evaluate(
            [new AcceptanceCriterion("launches", "The application launches.")],
            [Evidence("unknown", AcceptanceCriterionEvidenceOutcome.Satisfied)],
            Now));

        Assert.Throws<ArgumentException>(() => evaluator.Evaluate(
            [new AcceptanceCriterion("launches", "The application launches.")],
            [Evidence("launches", AcceptanceCriterionEvidenceOutcome.Satisfied) with { ToolCallId = "" }],
            Now));
    }

    [Fact]
    public void Rejects_partial_or_incompatible_verifier_provenance_on_evidence()
    {
        var criterion = new AcceptanceCriterion("behavior", "The requested behavior works.");

        Assert.Throws<ArgumentException>(() => evaluator.Evaluate(
            [criterion],
            [Evidence("behavior", AcceptanceCriterionEvidenceOutcome.Satisfied) with
            {
                VerifierId = "test-suite-summary"
            }],
            Now));

        Assert.Throws<ArgumentException>(() => evaluator.Evaluate(
            [criterion],
            [Evidence("behavior", AcceptanceCriterionEvidenceOutcome.Satisfied) with
            {
                VerifierId = "test-suite-summary",
                ResultKind = VerificationResultKind.TestSuite
            }],
            Now));
    }

    [Fact]
    public void Does_not_assess_an_empty_or_optional_only_goal()
    {
        Assert.Equal(
            AcceptanceGoalStatus.NotAssessed,
            evaluator.Evaluate([], [], Now).GoalStatus);

        Assert.Equal(
            AcceptanceGoalStatus.NotAssessed,
            evaluator.Evaluate(
                [new AcceptanceCriterion("nice-to-have", "Optional polish.", IsRequired: false)],
                [Evidence("nice-to-have", AcceptanceCriterionEvidenceOutcome.Satisfied)],
                Now).GoalStatus);
    }

    private static AcceptanceCriterionEvidence Evidence(
        string criterionId,
        AcceptanceCriterionEvidenceOutcome outcome,
        string toolCallId = "call-1") =>
        new(
            criterionId,
            "client-test-results",
            toolCallId,
            outcome,
            Now.AddMinutes(-1),
            Now.AddMinutes(4));
}
