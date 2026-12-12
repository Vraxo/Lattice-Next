using System.Collections.Immutable;
using Lattice.Client;
using Lattice.Core.Tools;
using Lattice.Core.Verification;
using Xunit;

namespace Lattice.Server.Tests;

public sealed class AcceptanceCriterionVerificationPlanProjectorTests
{
    [Fact]
    public void Projects_only_outstanding_required_criteria_and_globally_compatible_verifiers()
    {
        var evaluation = new LatticeAcceptanceCriteriaEvaluation(
            "PartiallyVerified",
            [
                Criterion("movement", "movement", "Unverified"),
                Criterion("sorting", "sorting", "Stale"),
                Criterion("done", "behavior", "Satisfied"),
                Criterion("optional", "behavior", "Unverified", isRequired: false)
            ]);
        var descriptors = new[]
        {
            Tool(
                "test-suite-tool",
                "Test suite",
                new VerifierCapability(
                    "test-suite-summary",
                    VerificationResultKind.TestSuite,
                    [AcceptanceCriterionKind.TestSuite],
                    "criterionId",
                    "outcome")),
            Tool(
                "behavior-tool",
                "Behavior verifier",
                new VerifierCapability(
                    "behavior-summary",
                    VerificationResultKind.ApplicationBehavior,
                    [AcceptanceCriterionKind.Movement, AcceptanceCriterionKind.Sorting],
                    "criterionId",
                    "outcome")),
            Tool(
                "invalid-overclaim",
                "Invalid overclaim",
                new VerifierCapability(
                    "overclaim",
                    VerificationResultKind.TestSuite,
                    [AcceptanceCriterionKind.Sorting],
                    "criterionId",
                    "outcome"))
        };

        var projected = AcceptanceCriterionVerificationPlanProjector.Project(evaluation, descriptors);

        Assert.Equal("VerificationRequired", projected.VerificationStopReason);
        Assert.Equal(["movement", "sorting"], projected.OutstandingCriteria.Select(item => item.CriterionId));
        var movement = projected.OutstandingCriteria[0];
        Assert.Equal("NoEvidence", movement.EvidenceGap);
        var movementOption = Assert.Single(movement.AvailableVerifiers);
        Assert.Equal("behavior-tool", movementOption.ToolId);
        Assert.Equal("behavior-summary", movementOption.VerifierId);
        Assert.Equal("ApplicationBehavior", movementOption.ResultKind);

        var sorting = projected.OutstandingCriteria[1];
        Assert.Equal("StaleEvidence", sorting.EvidenceGap);
        Assert.Equal("behavior-tool", Assert.Single(sorting.AvailableVerifiers).ToolId);
    }

    [Fact]
    public void Reports_no_compatible_verifier_when_discovered_tools_cannot_cover_the_criterion()
    {
        var evaluation = new LatticeAcceptanceCriteriaEvaluation(
            "Unverified",
            [Criterion("sorting", "sorting", "Unverified")]);
        var descriptors = new[]
        {
            Tool(
                "test-suite-tool",
                "Test suite",
                new VerifierCapability(
                    "test-suite-summary",
                    VerificationResultKind.TestSuite,
                    [AcceptanceCriterionKind.TestSuite],
                    "criterionId",
                    "outcome"))
        };

        var projected = AcceptanceCriterionVerificationPlanProjector.Project(evaluation, descriptors);

        Assert.Equal("NoCompatibleVerifier", projected.VerificationStopReason);
        Assert.Equal("NoEvidence", Assert.Single(projected.OutstandingCriteria).EvidenceGap);
        Assert.Empty(projected.OutstandingCriteria[0].AvailableVerifiers);
    }

    [Fact]
    public void Stops_when_required_evidence_failed_or_conflicts()
    {
        var failed = new LatticeAcceptanceCriteriaEvaluation(
            "Failed",
            [
                Criterion("failed", "behavior", "Failed"),
                Criterion("unfinished", "movement", "Unverified")
            ]);
        var conflicting = new LatticeAcceptanceCriteriaEvaluation(
            "Unverified",
            [Criterion("conflicting", "movement", "Conflicting")]);
        var verifier = Tool(
            "behavior-tool",
            "Behavior verifier",
            new VerifierCapability(
                "behavior-summary",
                VerificationResultKind.ApplicationBehavior,
                [AcceptanceCriterionKind.Movement, AcceptanceCriterionKind.Behavior],
                "criterionId",
                "outcome"));

        var failedPlan = AcceptanceCriterionVerificationPlanProjector.Project(failed, [verifier]);
        var conflictPlan = AcceptanceCriterionVerificationPlanProjector.Project(conflicting, [verifier]);

        Assert.Equal("RequiredCriterionFailed", failedPlan.VerificationStopReason);
        Assert.Empty(failedPlan.OutstandingCriteria.Single(item => item.CriterionId == "failed").AvailableVerifiers);
        Assert.Equal("ConflictingEvidence", conflictPlan.VerificationStopReason);
        Assert.Equal("ConflictingEvidence", Assert.Single(conflictPlan.OutstandingCriteria).EvidenceGap);
        Assert.Empty(conflictPlan.OutstandingCriteria[0].AvailableVerifiers);
    }

    [Fact]
    public void Reports_completion_and_no_required_criteria_without_suggesting_checks()
    {
        var complete = new LatticeAcceptanceCriteriaEvaluation(
            "Verified",
            [Criterion("done", "movement", "Satisfied")]);
        var optionalOnly = new LatticeAcceptanceCriteriaEvaluation(
            "NotAssessed",
            [Criterion("optional", "movement", "Unverified", isRequired: false)]);

        var completePlan = AcceptanceCriterionVerificationPlanProjector.Project(complete, []);
        var optionalPlan = AcceptanceCriterionVerificationPlanProjector.Project(optionalOnly, []);

        Assert.Equal("AllRequiredCriteriaSatisfied", completePlan.VerificationStopReason);
        Assert.Empty(completePlan.OutstandingCriteria);
        Assert.Equal("NoRequiredCriteria", optionalPlan.VerificationStopReason);
        Assert.Empty(optionalPlan.OutstandingCriteria);
    }

    [Fact]
    public void Distinguishes_an_inconclusive_claim_from_an_unattempted_criterion()
    {
        var evaluation = new LatticeAcceptanceCriteriaEvaluation(
            "Unverified",
            [Criterion("movement", "movement", "Unverified")])
        {
            VerificationResults =
            [
                new LatticeAcceptanceCriterionVerificationResult(
                    "movement",
                    "behavior-summary",
                    "ApplicationBehavior",
                    "Inconclusive",
                    "behavior-tool",
                    "call-one",
                    DateTimeOffset.UtcNow.AddMinutes(-1),
                    DateTimeOffset.UtcNow.AddMinutes(4),
                    "movement")
            ]
        };

        var projected = AcceptanceCriterionVerificationPlanProjector.Project(evaluation, []);

        Assert.Equal("InconclusiveEvidence", Assert.Single(projected.OutstandingCriteria).EvidenceGap);
    }

    private static LatticeAcceptanceCriterionAssessment Criterion(
        string id,
        string kind,
        string status,
        bool isRequired = true) =>
        new(
            id,
            $"Criterion {id}.",
            isRequired,
            status,
            ImmutableArray<LatticeAcceptanceCriterionEvidence>.Empty,
            Kind: kind);

    private static ToolDescriptor Tool(
        string id,
        string name,
        params VerifierCapability[] capabilities) =>
        new(
            id,
            name,
            $"Test descriptor for {id}.",
            ImmutableArray<ToolInputDescriptor>.Empty,
            VerificationCapabilities: capabilities.ToImmutableArray());
}
