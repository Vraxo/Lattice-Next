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

    [Theory]
    [InlineData(
        "Create a Python program that defines a function that accepts a list of records and a field name, then returns the records sorted by that field.",
        "ascending")]
    [InlineData(
        "Create a Python program that defines a function named sort_people that accepts a list of records named people and a field name named sort_key, then returns the records sorted by that field in descending order.",
        "descending")]
    public async Task Ordinary_record_sort_generation_derives_unverified_requirement_criteria(
        string request,
        string expectedDirection)
    {
        var client = new LatticeRuntimeClient();
        await using var session = await client.CreateSessionAsync(TestContext.Current.CancellationToken);

        var generated = await session.SubmitAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(LatticeTurnStatus.Completed, generated.Status);
        Assert.Contains(generated.Utterances, item => item.Kind == LatticeUtteranceResultKind.TaskCompleted);

        var status = await session.GetStatusAsync(TestContext.Current.CancellationToken);
        var evaluation = Assert.IsType<LatticeAcceptanceCriteriaEvaluation>(
            status.AcceptanceCriteriaEvaluation);
        var criterion = Assert.Single(evaluation.Criteria);

        Assert.Equal("Unverified", evaluation.GoalStatus);
        Assert.Equal("Unverified", criterion.Status);
        Assert.True(criterion.IsRequired);
        Assert.Empty(criterion.Evidence);
        Assert.Contains(expectedDirection, criterion.Description, StringComparison.Ordinal);
        Assert.Null(criterion.SourceConceptId);
        Assert.Null(criterion.SourceRelation);
        Assert.Equal("requirements[0].Body[0].Value", criterion.SourceRequirementPath);
        Assert.Equal("SemanticSortExpression", criterion.SourceRequirementType);
        Assert.StartsWith("program-sort-", criterion.Id, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Generation_without_derived_criteria_clears_previous_session_criteria()
    {
        var client = new LatticeRuntimeClient();
        await using var session = await client.CreateSessionAsync(TestContext.Current.CancellationToken);

        var game = await session.SubmitAsync(
            "Write Pong in Python.",
            TestContext.Current.CancellationToken);
        Assert.Equal(LatticeTurnStatus.Completed, game.Status);
        Assert.NotEmpty((await session.GetStatusAsync(TestContext.Current.CancellationToken))
            .AcceptanceCriteriaEvaluation!.Criteria);

        var ordinaryProgram = await session.SubmitAsync(
            "Write a Python program that fulfills this request: Define a function that accepts a person's name and returns a greeting. Call it with two different names.",
            TestContext.Current.CancellationToken);

        Assert.Equal(LatticeTurnStatus.Completed, ordinaryProgram.Status);
        Assert.Contains(
            ordinaryProgram.Utterances,
            item => item.Kind == LatticeUtteranceResultKind.TaskCompleted);
        Assert.Null((await session.GetStatusAsync(TestContext.Current.CancellationToken))
            .AcceptanceCriteriaEvaluation);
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
    [Fact]
    public async Task Successful_semantic_game_generation_retains_unverified_domain_criteria()
    {
        var client = new LatticeRuntimeClient();
        await using var session = await client.CreateSessionAsync(TestContext.Current.CancellationToken);

        var generated = await session.SubmitAsync(
            "Write Pong in Python.",
            TestContext.Current.CancellationToken);

        Assert.Equal(LatticeTurnStatus.Completed, generated.Status);
        Assert.Contains(generated.Utterances, item => item.Kind == LatticeUtteranceResultKind.TaskCompleted);

        var status = await session.GetStatusAsync(TestContext.Current.CancellationToken);
        var evaluation = Assert.IsType<LatticeAcceptanceCriteriaEvaluation>(
            status.AcceptanceCriteriaEvaluation);

        Assert.Equal("Unverified", evaluation.GoalStatus);
        Assert.Equal(11, evaluation.Criteria.Length);
        Assert.All(evaluation.Criteria, criterion =>
        {
            Assert.True(criterion.IsRequired);
            Assert.Equal("Unverified", criterion.Status);
            Assert.Empty(criterion.Evidence);
        });
        var winningCriterion = Assert.Single(evaluation.Criteria.Where(criterion =>
            criterion.Id == "game-winning-first-to-eleven-condition"));
        Assert.Equal("first-to-eleven-condition", winningCriterion.SourceConceptId);
        Assert.Equal("game-has-winning-condition", winningCriterion.SourceRelation);

        var wallCollisionCriterion = Assert.Single(evaluation.Criteria.Where(criterion =>
            criterion.Id == "game-collision-ball-wall-collision"));
        Assert.Equal("ball-wall-collision", wallCollisionCriterion.SourceConceptId);
        Assert.Equal("game-has-rule", wallCollisionCriterion.SourceRelation);
        var scoringCriterion = Assert.Single(evaluation.Criteria.Where(criterion =>
            criterion.Id == "game-scoring-left-goal-scoring"));
        Assert.Equal("left-goal-scoring", scoringCriterion.SourceConceptId);
        Assert.Equal("game-has-rule", scoringCriterion.SourceRelation);

        var movementCriterion = Assert.Single(evaluation.Criteria.Where(criterion =>
            criterion.Id == "game-movement-move-ball-horizontally"));
        Assert.Equal("move-ball-horizontally", movementCriterion.SourceConceptId);
        Assert.Equal("game-has-rule", movementCriterion.SourceRelation);
    }

}
