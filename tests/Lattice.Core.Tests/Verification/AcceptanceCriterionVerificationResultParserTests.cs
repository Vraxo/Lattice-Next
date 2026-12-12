using System.Collections.Immutable;
using Lattice.Core.Tools;
using Lattice.Core.Verification;
using Xunit;

namespace Lattice.Core.Tests.Verification;

public sealed class AcceptanceCriterionVerificationResultParserTests
{
    [Theory]
    [InlineData("satisfied", VerificationResultOutcome.Satisfied)]
    [InlineData("failed", VerificationResultOutcome.Failed)]
    [InlineData("partial", VerificationResultOutcome.Partial)]
    [InlineData("inconclusive", VerificationResultOutcome.Inconclusive)]
    public void Creates_claim_with_exact_criterion_and_tool_call_provenance(
        string outcomeText,
        VerificationResultOutcome expectedOutcome)
    {
        var observedAt = DateTimeOffset.UtcNow;
        var observation = CreateObservation(
            $$"""{"criterionId":"tests-pass","outcome":"{{outcomeText}}"}""");

        var success = AcceptanceCriterionVerificationResultParser.TryCreate(
            observation,
            CreateDescriptor(),
            [new AcceptanceCriterion("tests-pass", "Tests pass.", Kind: AcceptanceCriterionKind.TestSuite)],
            observedAt,
            observedAt.AddSeconds(1),
            out var results);

        Assert.True(success);
        var result = Assert.Single(results);
        Assert.Equal("tests-pass", result.CriterionId);
        Assert.Equal("test-suite-summary", result.VerifierId);
        Assert.Equal(VerificationResultKind.TestSuite, result.ResultKind);
        Assert.Equal(expectedOutcome, result.Outcome);
        Assert.Equal("test-suite.verifier", result.ToolId);
        Assert.Equal("call-test-suite", result.ToolCallId);
        Assert.Equal(observedAt, result.ObservedAt);
        Assert.Equal(observedAt.AddSeconds(300), result.FreshUntil);
    }

    [Fact]
    public void Criterion_ids_are_matched_exactly_and_case_sensitively()
    {
        Assert.False(TryCreate(
            """{"criterionId":"Tests-Pass","outcome":"satisfied"}""",
            [new AcceptanceCriterion("tests-pass", "Tests pass.", Kind: AcceptanceCriterionKind.TestSuite)],
            out _));
    }

    [Fact]
    public void Does_not_accept_a_claim_for_an_unknown_criterion()
    {
        Assert.False(TryCreate(
            """{"criterionId":"unknown","outcome":"satisfied"}""",
            [new AcceptanceCriterion("known", "Known criterion.", Kind: AcceptanceCriterionKind.TestSuite)],
            out _));
    }

    [Fact]
    public void Does_not_accept_a_claim_for_a_criterion_kind_the_verifier_does_not_cover()
    {
        Assert.False(TryCreate(
            """{"criterionId":"sorts","outcome":"satisfied"}""",
            [new AcceptanceCriterion("sorts", "Values are sorted.", Kind: AcceptanceCriterionKind.Sorting)],
            out _));
    }

    [Fact]
    public void Rejects_a_manifest_declaring_an_incompatible_result_kind_and_criterion_kind()
    {
        var now = DateTimeOffset.UtcNow;
        var descriptor = CreateDescriptor(
            VerificationResultKind.TestSuite,
            [AcceptanceCriterionKind.Sorting]);

        Assert.False(AcceptanceCriterionVerificationResultParser.TryCreate(
            CreateObservation("""{"criterionId":"sorts","outcome":"satisfied"}"""),
            descriptor,
            [new AcceptanceCriterion("sorts", "Values are sorted.", Kind: AcceptanceCriterionKind.Sorting)],
            now,
            now.AddSeconds(1),
            out _));
    }

    [Fact]
    public void Accepts_application_behavior_verification_for_a_declared_movement_criterion()
    {
        var now = DateTimeOffset.UtcNow;
        var descriptor = CreateDescriptor(
            VerificationResultKind.ApplicationBehavior,
            [AcceptanceCriterionKind.Movement]);

        var success = AcceptanceCriterionVerificationResultParser.TryCreate(
            CreateObservation("""{"criterionId":"movement","outcome":"satisfied"}"""),
            descriptor,
            [new AcceptanceCriterion("movement", "The paddle moves as requested.", Kind: AcceptanceCriterionKind.Movement)],
            now,
            now.AddSeconds(1),
            out var results);

        Assert.True(success);
        var result = Assert.Single(results);
        Assert.Equal(AcceptanceCriterionKind.Movement, result.CriterionKind);
        Assert.Equal(VerificationResultKind.ApplicationBehavior, result.ResultKind);
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("passed")]
    [InlineData("")]
    public void Rejects_unsupported_outcomes(string outcome)
    {
        Assert.False(TryCreate(
            $$"""{"criterionId":"tests-pass","outcome":"{{outcome}}"}""",
            [new AcceptanceCriterion("tests-pass", "Tests pass.", Kind: AcceptanceCriterionKind.TestSuite)],
            out _));
    }

    [Fact]
    public void Requires_both_bound_claim_properties_or_neither()
    {
        Assert.False(TryCreate(
            """{"criterionId":"tests-pass"}""",
            [new AcceptanceCriterion("tests-pass", "Tests pass.", Kind: AcceptanceCriterionKind.TestSuite)],
            out _));
    }

    [Fact]
    public void Rejects_ambiguous_multiple_capabilities_claiming_the_same_criterion()
    {
        var descriptor = new ToolDescriptor(
            "test-suite.verifier",
            "Test suite verifier",
            "Returns bounded verifier claims.",
            ImmutableArray<ToolInputDescriptor>.Empty,
            VerificationCapabilities:
            [
                new VerifierCapability(
                    "first-result",
                    VerificationResultKind.TestSuite,
                    [AcceptanceCriterionKind.TestSuite],
                    "firstCriterionId",
                    "firstOutcome"),
                new VerifierCapability(
                    "second-result",
                    VerificationResultKind.TestSuite,
                    [AcceptanceCriterionKind.TestSuite],
                    "secondCriterionId",
                    "secondOutcome")
            ]);
        var observedAt = DateTimeOffset.UtcNow;
        var observation = CreateObservation(
            """{"firstCriterionId":"tests-pass","firstOutcome":"satisfied","secondCriterionId":"tests-pass","secondOutcome":"failed"}""");

        Assert.False(AcceptanceCriterionVerificationResultParser.TryCreate(
            observation,
            descriptor,
            [new AcceptanceCriterion("tests-pass", "Tests pass.", Kind: AcceptanceCriterionKind.TestSuite)],
            observedAt,
            observedAt.AddSeconds(1),
            out _));
    }

    [Fact]
    public void Accepts_a_tool_result_without_a_verifier_claim()
    {
        var observedAt = DateTimeOffset.UtcNow;
        var success = AcceptanceCriterionVerificationResultParser.TryCreate(
            CreateObservation("""{"status":"completed"}"""),
            CreateDescriptor(),
            [new AcceptanceCriterion("tests-pass", "Tests pass.", Kind: AcceptanceCriterionKind.TestSuite)],
            observedAt,
            observedAt.AddSeconds(1),
            out var results);

        Assert.True(success);
        Assert.Empty(results);
    }

    [Fact]
    public void Rejects_duplicate_json_properties()
    {
        Assert.False(TryCreate(
            """{"criterionId":"tests-pass","criterionId":"other","outcome":"satisfied"}""",
            [new AcceptanceCriterion("tests-pass", "Tests pass.", Kind: AcceptanceCriterionKind.TestSuite)],
            out _));
    }

    [Fact]
    public void Rejects_oversized_tool_output()
    {
        var content = new string('x', AcceptanceCriterionVerificationResultParser.MaximumContentLength + 1);
        Assert.False(TryCreate(
            content,
            [new AcceptanceCriterion("tests-pass", "Tests pass.", Kind: AcceptanceCriterionKind.TestSuite)],
            out _));
    }

    [Fact]
    public void Rejects_missing_or_mismatched_tool_call_provenance()
    {
        var observedAt = DateTimeOffset.UtcNow;
        var descriptor = CreateDescriptor();

        Assert.False(AcceptanceCriterionVerificationResultParser.TryCreate(
            new ToolObservation(descriptor.Id, """{"criterionId":"tests-pass","outcome":"satisfied"}"""),
            descriptor,
            [new AcceptanceCriterion("tests-pass", "Tests pass.", Kind: AcceptanceCriterionKind.TestSuite)],
            observedAt,
            observedAt.AddSeconds(1),
            out _));

        Assert.False(AcceptanceCriterionVerificationResultParser.TryCreate(
            new ToolObservation(descriptor.Id, """{"criterionId":"tests-pass","outcome":"satisfied"}""", "call-1", "other.function"),
            descriptor,
            [new AcceptanceCriterion("tests-pass", "Tests pass.", Kind: AcceptanceCriterionKind.TestSuite)],
            observedAt,
            observedAt.AddSeconds(1),
            out _));
    }

    [Fact]
    public void Rejects_future_and_expired_verifier_claims()
    {
        var now = DateTimeOffset.UtcNow;
        var observation = CreateObservation("""{"criterionId":"tests-pass","outcome":"satisfied"}""");
        var criteria = new[] { new AcceptanceCriterion("tests-pass", "Tests pass.", Kind: AcceptanceCriterionKind.TestSuite) };

        Assert.False(AcceptanceCriterionVerificationResultParser.TryCreate(
            observation,
            CreateDescriptor(),
            criteria,
            now.AddSeconds(1),
            now,
            out _));

        Assert.False(AcceptanceCriterionVerificationResultParser.TryCreate(
            observation,
            CreateDescriptor(),
            criteria,
            now,
            now.AddSeconds(301),
            out _));
    }

    [Fact]
    public void Allows_repeated_runs_from_the_same_verifier_for_one_criterion()
    {
        var result = new AcceptanceCriterionVerificationResult(
            "tests-pass",
            "test-suite-summary",
            VerificationResultKind.TestSuite,
            VerificationResultOutcome.Satisfied,
            "test-suite.verifier",
            "call-one",
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow.AddMinutes(5));
        var repeated = result with
        {
            Outcome = VerificationResultOutcome.Failed,
            ToolCallId = "call-two"
        };

        Assert.True(AcceptanceCriterionVerificationResultParser.TryCombine(
            [result],
            [repeated],
            out var combined));
        Assert.Equal(2, combined.Length);

        var duplicateCall = repeated with
        {
            VerifierId = "another-verifier",
            ToolCallId = result.ToolCallId
        };
        Assert.False(AcceptanceCriterionVerificationResultParser.TryCombine(
            [result],
            [duplicateCall],
            out _));
    }

    [Fact]
    public void Allows_the_same_manifest_local_verifier_id_on_different_tools()
    {
        var first = new AcceptanceCriterionVerificationResult(
            "tests-pass",
            "test-suite-summary",
            VerificationResultKind.TestSuite,
            VerificationResultOutcome.Satisfied,
            "first.test-suite.verifier",
            "call-one",
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow.AddMinutes(5));
        var second = first with
        {
            ToolId = "second.test-suite.verifier",
            ToolCallId = "call-two"
        };

        Assert.True(AcceptanceCriterionVerificationResultParser.TryCombine(
            [first],
            [second],
            out var combined));
        Assert.Equal(2, combined.Length);
    }

    [Fact]
    public void Rejects_result_sets_that_exceed_the_conversation_limit()
    {
        var results = Enumerable.Range(0, 64)
            .Select(index => new AcceptanceCriterionVerificationResult(
                $"criterion-{index}",
                $"verifier-{index}",
                VerificationResultKind.TestSuite,
                VerificationResultOutcome.Satisfied,
                "tool",
                $"call-{index}",
                DateTimeOffset.UtcNow,
                DateTimeOffset.UtcNow.AddMinutes(5)))
            .ToImmutableArray();
        var extra = new AcceptanceCriterionVerificationResult(
            "criterion-extra",
            "verifier-extra",
            VerificationResultKind.TestSuite,
            VerificationResultOutcome.Satisfied,
            "tool",
            "call-extra",
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow.AddMinutes(5));

        Assert.False(AcceptanceCriterionVerificationResultParser.TryCombine(
            results,
            [extra],
            out _));
    }

    private static bool TryCreate(
        string content,
        IEnumerable<AcceptanceCriterion> criteria,
        out ImmutableArray<AcceptanceCriterionVerificationResult> results)
    {
        var observedAt = DateTimeOffset.UtcNow;
        return AcceptanceCriterionVerificationResultParser.TryCreate(
            CreateObservation(content),
            CreateDescriptor(),
            criteria,
            observedAt,
            observedAt.AddSeconds(1),
            out results);
    }

    private static ToolDescriptor CreateDescriptor(
        VerificationResultKind resultKind = VerificationResultKind.TestSuite,
        ImmutableArray<AcceptanceCriterionKind> criterionKinds = default) =>
        new(
            "test-suite.verifier",
            "Test suite verifier",
            "Returns an explicitly scoped test-run result.",
            ImmutableArray<ToolInputDescriptor>.Empty,
            VerificationCapabilities:
            [
                new VerifierCapability(
                    "test-suite-summary",
                    resultKind,
                    criterionKinds.IsDefault
                        ? ImmutableArray.Create(AcceptanceCriterionKind.TestSuite)
                        : criterionKinds,
                    "criterionId",
                    "outcome",
                    300)
            ]);

    private static ToolObservation CreateObservation(string content) =>
        new("test-suite.verifier", content, "call-test-suite", "test-suite.verifier");
}
