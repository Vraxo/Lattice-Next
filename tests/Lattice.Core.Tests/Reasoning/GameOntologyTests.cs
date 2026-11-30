using System.Collections.Immutable;
using System.Text.Json.Nodes;
using Lattice.Core.Generation;
using Lattice.Core.Knowledge;
using Lattice.Core.Reasoning;
using Xunit;

namespace Lattice.Core.Tests.Reasoning;

public sealed class GameOntologyTests
{
    private static readonly string[] Collections =
    [
        "concepts", "lexemes", "relations", "definitions",
        "relationAssertions", "dataProperties", "dataAssertions"
    ];

    [Theory]
    [InlineData("Write Pong in Python.")]
    [InlineData("Create a Pong game.")]
    [InlineData("Make a two-player paddle-and-ball game where the first player to 11 wins.")]
    public void Game_resolver_matches_names_and_descriptive_lexemes_to_the_same_profile(string request)
    {
        var json = ComposeModel(includeNumericExample: false);
        Assert.True(new SemanticWorldModelLoader().TryLoad(json, out var model, out var error), error);
        var world = model!;
        var reasoner = new SemanticWorldModelReasoner(world);

        Assert.True(SemanticGameProfileResolver.TryResolve(world, reasoner, request, out var profile));
        Assert.Equal("pong", profile!.Game.Id);
        Assert.Equal(2, profile.GetRelations("game-has-player").Length);
        Assert.Contains(profile.Configuration, assertion =>
            assertion.Property == "field-width-pixels" && assertion.Value == "640");
        Assert.Contains(profile.Configuration, assertion =>
            assertion.Property == "winning-score-value" && assertion.Value == "11");
        var configurationOverrides = new Dictionary<string, string> { ["winning-score-value"] = "15" };
        Assert.True(Lattice.Core.Generation.SemanticGameRequirementProjector.TryCreate(
            profile, configurationOverrides,
            out var program, out var projectionError), projectionError);
        Assert.Contains(program!.Requirements, requirement =>
            requirement is AssignmentRequirement assignment &&
            assignment.VariableName == "left_score_winning_score_value" &&
            assignment.Value is SemanticNumberExpression { Value: "15" });
        var relationshipAssignments = program.Requirements.OfType<AssignmentRequirement>()
            .Where(assignment => assignment.VariableName.StartsWith("pong_relationships_", StringComparison.Ordinal))
            .ToArray();
        Assert.All(relationshipAssignments, assignment =>
            Assert.InRange(Assert.IsType<SemanticListLiteralExpression>(assignment.Value).Items.Length, 1, 64));
        var projectedRelationships = relationshipAssignments
            .SelectMany(assignment => Assert.IsType<SemanticListLiteralExpression>(assignment.Value).Items)
            .OfType<SemanticRecordLiteralExpression>()
            .ToArray();
        Assert.Equal(profile!.Relations.DistinctBy(assertion =>
            (assertion.Subject, assertion.Relation, assertion.Object)).Count(), projectedRelationships.Length);
        Assert.Contains(projectedRelationships, record =>
            record.Entries.Any(entry => entry.Name == "subject" &&
                entry.Value is SemanticTextExpression { Value: "left-up-control" }) &&
            record.Entries.Any(entry => entry.Name == "relation" &&
                entry.Value is SemanticTextExpression { Value: "control-activated-by" }) &&
            record.Entries.Any(entry => entry.Name == "object" &&
                entry.Value is SemanticTextExpression { Value: "w-key" }));
        var languageLoader = new GenerationLanguagePackLoader();
        Assert.True(languageLoader.TryLoadEmbedded(out var packs, out projectionError), projectionError);
        Assert.True(SemanticProgramPlanner.TryPlan(program, packs["python"], out var statements, out projectionError), projectionError);
        Assert.Contains("left_score_winning_score_value = 15", SemanticProgramPlanner.Render(statements), StringComparison.Ordinal);
        Assert.True(SemanticGameMovementRequirementProjector.TryCreate(profile,
            out var movementInitialValues, out var movementFunction, out projectionError), projectionError);
        Assert.Equal(2, movementInitialValues.Length);
        Assert.Equal(4, movementFunction!.Parameters.Count(parameter => parameter.Kind == SemanticValueKind.Boolean));
        Assert.Equal(4, movementFunction.Body.OfType<ConditionalRequirement>().Count());
        Assert.Equal(2, movementFunction.Body.OfType<AugmentedAssignmentRequirement>().Count());
        Assert.Contains(movementFunction.Parameters, parameter => parameter.Name == "w_key_pressed");
        Assert.Contains(movementFunction.Parameters, parameter => parameter.Name == "up_arrow_key_pressed");
        Assert.True(SemanticGameCollisionRequirementProjector.TryAddToUpdateFunction(profile,
            movementFunction, out var collisionFunction, out projectionError), projectionError);
        Assert.Equal(8, collisionFunction!.Body.OfType<ConditionalRequirement>().Count());
        Assert.Contains(collisionFunction.Parameters, parameter => parameter.Name == "ball_hits_top_occurred");
        Assert.Contains(collisionFunction.Parameters, parameter => parameter.Name == "ball_hits_left_paddle_occurred");
        var executableRequirements = new SemanticProgram(program.Requirements
            .AddRange(movementInitialValues)
            .Add(collisionFunction!));
        Assert.True(SemanticProgramPlanner.TryPlan(executableRequirements, packs["python"],
            out var executableStatements, out projectionError), projectionError);
        Assert.Contains("if ball_hits_top_occurred:", SemanticProgramPlanner.Render(executableStatements), StringComparison.Ordinal);
        Assert.True(SemanticGameScoringRequirementProjector.TryAddToUpdateFunction(profile,
            collisionFunction, out var scoringFunction, out projectionError), projectionError);
        Assert.Equal(10, scoringFunction!.Body.OfType<ConditionalRequirement>().Count());
        Assert.Contains(scoringFunction.Parameters, parameter => parameter.Name == "ball_crosses_left_goal_occurred");
        Assert.Contains(scoringFunction.Parameters, parameter => parameter.Name == "left_score_current_score_value");
        var scoredProgram = new SemanticProgram(program.Requirements
            .AddRange(movementInitialValues)
            .Add(scoringFunction));
        Assert.True(SemanticProgramPlanner.TryPlan(scoredProgram, packs["python"],
            out var scoredStatements, out projectionError), projectionError);
        Assert.Contains("right_score_current_score_value += 1", SemanticProgramPlanner.Render(scoredStatements), StringComparison.Ordinal);
        Assert.True(SemanticGameWinningRequirementProjector.TryCreateGameActiveFunction(profile,
            configurationOverrides, out var activeFunction, out projectionError), projectionError);
        Assert.Equal(SemanticValueKind.Boolean, activeFunction!.ReturnKind);
        var activeTest = Assert.IsType<SemanticBinaryExpression>(
            Assert.IsType<ReturnRequirement>(Assert.Single(activeFunction.Body)).Value);
        Assert.Equal(SemanticExpressionOperator.And, activeTest.Operator);
        Assert.Contains(activeFunction.Parameters, parameter =>
            parameter.Name == "left_score_winning_score_value" && parameter.Kind == SemanticValueKind.Number);
        var completedProgram = new SemanticProgram(program.Requirements
            .AddRange(movementInitialValues)
            .Add(scoringFunction!)
            .Add(activeFunction));
        Assert.True(SemanticProgramPlanner.TryPlan(completedProgram, packs["python"],
            out var completedStatements, out projectionError), projectionError);
        Assert.Contains("def is_game_active(", SemanticProgramPlanner.Render(completedStatements), StringComparison.Ordinal);
        Assert.Contains("left_score_current_score_value < left_score_winning_score_value", SemanticProgramPlanner.Render(completedStatements), StringComparison.Ordinal);
        Assert.True(SemanticGameInteractionRequirementProjector.TryCreate(profile,
            out var interactionDetector, out projectionError), projectionError);
        var interactionState = Assert.IsType<SemanticRecordLiteralExpression>(
            Assert.IsType<ReturnRequirement>(Assert.Single(interactionDetector!.Body)).Value);
        Assert.Equal(6, interactionState.Entries.Length);
        Assert.Contains(interactionState.Entries, entry => entry.Name == "ball_hits_top_occurred");
        Assert.Contains(interactionState.Entries, entry => entry.Name == "ball_crosses_left_goal_occurred");
        var detectorProgram = new SemanticProgram(program.Requirements.Add(interactionDetector!));
        Assert.True(SemanticProgramPlanner.TryPlan(detectorProgram, packs["python"],
            out var detectorStatements, out projectionError), projectionError);
        Assert.Contains("def detect_game_interactions(", SemanticProgramPlanner.Render(detectorStatements), StringComparison.Ordinal);
        Assert.False(SemanticGameProfileResolver.TryResolve(world, reasoner,
            "Make an unsupported space shooter game.", out _));
    }

    [Fact]
    public void Game_mechanics_project_from_renamed_entities_and_non_default_values()
    {
        var json = ComposeModel(includeNumericExample: false);
        Assert.True(new SemanticWorldModelLoader().TryLoad(json, out var model, out var error), error);
        var world = model!;
        var reasoner = new SemanticWorldModelReasoner(world);
        Assert.True(SemanticGameProfileResolver.TryResolve(world, reasoner,
            "Create a Pong game.", out var sourceProfile));

        var preservedConcepts = new HashSet<string>(StringComparer.Ordinal)
        {
            "x-axis", "y-axis", "positive-direction", "negative-direction",
            "upward-direction", "downward-direction", "center-point", "top-left-corner",
            "game", "player", "playing-field", "game-entity", "control", "game-state",
            "objective", "score", "winning-condition", "termination-condition",
            "movement-rule", "collision-rule", "scoring-rule", "game-interaction",
            "coordinate-axis", "movement-direction", "position-anchor", "game-boundary", "goal-boundary"
        };
        var individualIds = sourceProfile!.Relations
            .Where(assertion => assertion.Relation == "instance-of")
            .Select(assertion => assertion.Subject)
            .Where(id => !preservedConcepts.Contains(id))
            .Distinct(StringComparer.Ordinal)
            .ToDictionary(id => id, id => "alternate-" + id, StringComparer.Ordinal);
        string Rename(string id) => individualIds.TryGetValue(id, out var renamed) ? renamed : id;

        var alternateProfile = sourceProfile with
        {
            Game = sourceProfile.Game with { Id = Rename(sourceProfile.Game.Id), Label = "Alternate Pong" },
            Relations = sourceProfile.Relations.Select(assertion => assertion with
            {
                Subject = Rename(assertion.Subject),
                Object = Rename(assertion.Object)
            }).ToImmutableArray(),
            Configuration = sourceProfile.Configuration.Select(assertion => assertion with
            {
                Subject = Rename(assertion.Subject),
                Value = assertion.Subject == "move-ball-horizontally" &&
                    assertion.Property == "movement-speed-per-frame" ? "7" : assertion.Value
            }).ToImmutableArray()
        };

        Assert.True(SemanticGameMovementRequirementProjector.TryCreate(alternateProfile,
            out var initialValues, out var movementFunction, out error), error);
        Assert.Contains(initialValues, assignment =>
            assignment.VariableName == "alternate_pong_ball_x_axis_velocity_per_frame" &&
            assignment.Value is SemanticNumberExpression { Value: "7" });
        Assert.Contains(movementFunction!.Parameters, parameter =>
            parameter.Name == "alternate_pong_ball_entity_x_position_pixels");
        Assert.True(SemanticGameInteractionRequirementProjector.TryCreate(alternateProfile,
            out var interactions, out error), error);
        var interactionReturn = Assert.IsType<SemanticRecordLiteralExpression>(
            Assert.IsType<ReturnRequirement>(Assert.Single(interactions!.Body)).Value);
        Assert.Contains(interactionReturn.Entries, entry => entry.Name == "alternate_ball_crosses_left_goal_occurred");
        Assert.Contains(interactions.Parameters, parameter =>
            parameter.Name == "alternate_pong_ball_entity_x_position_pixels");
        Assert.True(SemanticGameProgramComposer.TryCreateFromRequest(alternateProfile, null,
            out var alternateProgram, out error), error);
        Assert.Contains(alternateProgram!.Requirements, requirement =>
            requirement is FunctionRequirement function && function.Name == "advance_game_state" &&
            function.Parameters.Any(parameter => parameter.Name == "alternate_left_score_current_score_value"));
        Assert.Contains(alternateProgram.Requirements, requirement =>
            requirement is FunctionRequirement function && function.Name == "is_game_active" &&
            function.Parameters.Any(parameter => parameter.Name == "alternate_left_score_winning_score_value"));
    }

    [Fact]
    public void Explicit_declared_control_input_binding_overrides_the_profile_default()
    {
        var json = ComposeModel(includeNumericExample: false);
        Assert.True(new SemanticWorldModelLoader().TryLoad(json, out var model, out var error), error);
        var world = model!;
        var reasoner = new SemanticWorldModelReasoner(world);
        Assert.True(SemanticGameProfileResolver.TryResolve(world, reasoner, "Create a Pong game.", out var profile));

        Assert.True(SemanticGameControlInputOverrideResolver.TryApply(profile!,
            "Create a Pong game and change left-up-control to up-arrow-key.",
            out var resolved, out error), error);
        Assert.Equal("up-arrow-key", Assert.Single(resolved!.Relations
            .Where(assertion => assertion.Subject == "left-up-control" &&
                assertion.Relation == "control-activated-by")).Object);
        Assert.Equal("w-key", Assert.Single(profile!.Relations
            .Where(assertion => assertion.Subject == "left-up-control" &&
                assertion.Relation == "control-activated-by")).Object);

        Assert.False(SemanticGameControlInputOverrideResolver.TryApply(profile,
            "Create a Pong game and set left-up-control to w-key and left-up-control to s-key.",
            out _, out error));
        Assert.Contains("conflicting input bindings", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Explicit_numeric_property_values_override_profile_defaults_without_guessing()
    {
        var json = ComposeModel(includeNumericExample: false);
        Assert.True(new SemanticWorldModelLoader().TryLoad(json, out var model, out var error), error);
        var world = model!;
        var reasoner = new SemanticWorldModelReasoner(world);
        Assert.True(SemanticGameProfileResolver.TryResolve(world, reasoner,
            "Create a Pong game with field width of 900 pixels; first player to 15 wins.", out var profile));

        Assert.True(SemanticGameConfigurationOverrideResolver.TryExtract(profile!,
            "Create a Pong game with field width of 900 pixels; first player to 15 wins.",
            out var overrides, out error), error);
        Assert.Equal("900", overrides["field-width-pixels"]);
        Assert.Equal("15", overrides["winning-score-value"]);
        Assert.True(SemanticGameConfigurationOverrideResolver.TryExtract(profile!,
            "Create a Pong game with the ball y position to 8.", out var ballPositionOverrides, out error), error);
        var ballYKey = SemanticGameConfigurationOverrideResolver.CreateSubjectPropertyKey(
            "pong-ball", "entity-y-position-pixels");
        Assert.Equal("8", ballPositionOverrides[ballYKey]);
        Assert.DoesNotContain("entity-y-position-pixels", ballPositionOverrides.Keys);
        Assert.True(SemanticGameRequirementProjector.TryCreateFromRequest(profile!,
            "Create a Pong game with the ball y position to 8.", out var ballPositionProgram, out error), error);
        Assert.Contains(ballPositionProgram!.Requirements.OfType<AssignmentRequirement>(), assignment =>
            assignment.VariableName == "pong_ball_entity_y_position_pixels" &&
            assignment.Value is SemanticNumberExpression { Value: "8" });
        Assert.Contains(ballPositionProgram.Requirements.OfType<AssignmentRequirement>(), assignment =>
            assignment.VariableName == "left_paddle_entity_y_position_pixels" &&
            assignment.Value is SemanticNumberExpression { Value: "210" });
        Assert.True(SemanticGameRequirementProjector.TryCreateFromRequest(profile!,
            "Create a Pong game with field width of 900 pixels; first player to 15 wins.",
            out var program, out error), error);
        Assert.Contains(program!.Requirements.OfType<AssignmentRequirement>(), assignment =>
            assignment.VariableName == "pong_field_field_width_pixels" &&
            assignment.Value is SemanticNumberExpression { Value: "900" });
        Assert.Contains(program.Requirements.OfType<AssignmentRequirement>(), assignment =>
            assignment.VariableName == "left_score_winning_score_value" &&
            assignment.Value is SemanticNumberExpression { Value: "15" });

        Assert.True(SemanticGameProgramComposer.TryCreateFromRequest(profile!,
            "Create a Pong game with field width of 900 pixels, movement speed 7, points awarded 2; first player to 15 wins.",
            out var composedProgram, out error), error);
        Assert.Contains(composedProgram!.Requirements, requirement =>
            requirement is FunctionRequirement function && function.Name == "detect_game_interactions");
        Assert.Contains(composedProgram.Requirements, requirement =>
            requirement is FunctionRequirement function && function.Name == "advance_game_state");
        Assert.Contains(composedProgram.Requirements, requirement =>
            requirement is FunctionRequirement function && function.Name == "is_game_active");
        Assert.Contains(composedProgram.Requirements, requirement =>
            requirement is FunctionRequirement function && function.Name == "advance_game_frame" &&
            function.Parameters.All(parameter => parameter.Name != "ball_hits_top_occurred"));
        Assert.Contains(composedProgram.Requirements, requirement =>
            requirement is FunctionRequirement function && function.Name == "run_game_frames");
        Assert.Contains(composedProgram.Requirements.OfType<AssignmentRequirement>(), assignment =>
            assignment.VariableName == "pong_field_field_width_pixels" &&
            assignment.Value is SemanticNumberExpression { Value: "900" });
        Assert.Contains(composedProgram.Requirements.OfType<AssignmentRequirement>(), assignment =>
            assignment.VariableName == "move_ball_horizontally_movement_speed_per_frame" &&
            assignment.Value is SemanticNumberExpression { Value: "7" });
        var languageLoader = new GenerationLanguagePackLoader();
        Assert.True(languageLoader.TryLoadEmbedded(out var packs, out error), error);
        Assert.True(SemanticProgramPlanner.TryPlan(composedProgram, packs["python"],
            out var composedStatements, out error), error);
        var composedSource = SemanticProgramPlanner.Render(composedStatements);
        Assert.Contains("def detect_game_interactions(", composedSource, StringComparison.Ordinal);
        Assert.Contains("def advance_game_state(", composedSource, StringComparison.Ordinal);
        Assert.Contains("def is_game_active(", composedSource, StringComparison.Ordinal);
        Assert.Contains("def advance_game_frame(", composedSource, StringComparison.Ordinal);
        Assert.Contains("detect_game_interactions(", composedSource, StringComparison.Ordinal);
        Assert.Contains("advance_game_state(", composedSource, StringComparison.Ordinal);
        Assert.Contains("def run_game_frames(", composedSource, StringComparison.Ordinal);
        Assert.Contains("while is_game_active(", composedSource, StringComparison.Ordinal);
        Assert.Contains("next_game_state[\"left_score_current_score_value\"]", composedSource, StringComparison.Ordinal);
        Assert.Contains("pong_ball_x_axis_velocity_per_frame = 7", composedSource, StringComparison.Ordinal);
        Assert.Contains("right_score_current_score_value += 2", composedSource, StringComparison.Ordinal);

        var keyboardBindings = new Dictionary<string, SemanticExpression>(StringComparer.Ordinal)
        {
            ["w-key"] = new SemanticApiExpression("pygame-key-w"),
            ["s-key"] = new SemanticApiExpression("pygame-key-s"),
            ["up-arrow-key"] = new SemanticApiExpression("pygame-key-up"),
            ["down-arrow-key"] = new SemanticApiExpression("pygame-key-down")
        };
        Assert.True(SemanticGameProgramComposer.TryCreateFromRequest(profile!,
            "Create a Pong game.", keyboardBindings, new SemanticApiExpression("pygame-keys"),
            new SemanticGameGraphicsApiContracts("pygame-draw-rectangle", "pygame-draw-circle",
                "pygame-surface-fill", "pygame-present"), out var inputProgram, out error), error);
        var inputRequirements = inputProgram!.Requirements.Insert(0, new ImportRequirement("pygame"));
        Assert.True(SemanticProgramPlanner.TryPlan(new SemanticProgram(inputRequirements), packs["python"],
            out var inputStatements, out error), error);
        var inputSource = SemanticProgramPlanner.Render(inputStatements);
        Assert.Contains("def read_game_controls(game_input_state):", inputSource, StringComparison.Ordinal);
        Assert.Contains("game_input_state[pygame.K_w]", inputSource, StringComparison.Ordinal);
        Assert.Contains("current_game_controls = read_game_controls(pygame.key.get_pressed())", inputSource, StringComparison.Ordinal);
        Assert.Contains("current_game_controls[\"w_key_pressed\"]", inputSource, StringComparison.Ordinal);
        Assert.Contains("def render_game_state(", inputSource, StringComparison.Ordinal);
        Assert.Contains("pygame.draw.rect(", inputSource, StringComparison.Ordinal);
        Assert.Contains("pygame.draw.circle(", inputSource, StringComparison.Ordinal);
        Assert.Contains("pygame.display.flip()", inputSource, StringComparison.Ordinal);
        Assert.Contains("(screen).fill(\"black\")", inputSource, StringComparison.Ordinal);
        Assert.Contains("pygame.draw.rect(screen, \"white\"", inputSource, StringComparison.Ordinal);
        Assert.Contains("render_game_state(", inputSource, StringComparison.Ordinal);
        Assert.Contains("return {", inputSource, StringComparison.Ordinal);

        Assert.False(SemanticGameConfigurationOverrideResolver.TryExtract(profile!,
            "Set the field width to 900 and 1000.", out _, out error));
        Assert.Contains("more than one explicit value", error, StringComparison.Ordinal);
        Assert.True(SemanticGameConfigurationOverrideResolver.TryExtract(profile!,
            "Create a Pong game with an arcade feel.", out var noOverrides, out error), error);
        Assert.Empty(noOverrides);
    }

    [Fact]
    public void Breakout_profile_reuses_game_resolution_and_requirement_projection()
    {
        var json = ComposeModel(includeNumericExample: false, includeBreakout: true);
        Assert.True(new SemanticWorldModelLoader().TryLoad(json, out var model, out var error), error);
        var world = model!;
        var reasoner = new SemanticWorldModelReasoner(world);
        Assert.True(SemanticGameProfileResolver.TryResolve(world, reasoner,
            "Make a single-player brick-breaking game.", out var profile));
        Assert.Equal("breakout", profile!.Game.Id);
        Assert.Equal(7, reasoner.GetRelations("breakout", "game-has-entity").Length);
        Assert.Equal("400", Assert.Single(profile.GetConfiguration("field-width-pixels")).Value);

        var bindings = new Dictionary<string, SemanticExpression>(StringComparer.Ordinal)
        {
            ["left-arrow-key"] = new SemanticApiExpression("pygame-key-left"),
            ["right-arrow-key"] = new SemanticApiExpression("pygame-key-right")
        };
        Assert.True(SemanticGameProgramComposer.TryCreateFromRequest(profile,
            "Make a single-player brick-breaking game.", bindings, new SemanticApiExpression("pygame-keys"),
            new SemanticGameGraphicsApiContracts("pygame-draw-rectangle", "pygame-draw-circle",
                "pygame-surface-fill", "pygame-present"), out var program, out error), error);
        Assert.Contains(program!.Requirements, requirement =>
            requirement is FunctionRequirement function && function.Name == "detect_game_interactions");
        Assert.Contains(program.Requirements, requirement =>
            requirement is FunctionRequirement function && function.Name == "advance_game_state" &&
            function.Parameters.Any(parameter => parameter.Name == "ball_entity_x_position_pixels"));
        Assert.Contains(program.Requirements, requirement =>
            requirement is FunctionRequirement function && function.Name == "is_game_active");
        Assert.Contains(program.Requirements, requirement =>
            requirement is FunctionRequirement function && function.Name == "render_game_state");

        var loader = new GenerationLanguagePackLoader();
        Assert.True(loader.TryLoadEmbedded(out var packs, out error), error);
        var requirements = program.Requirements.Insert(0, new ImportRequirement("pygame"));
        Assert.True(SemanticProgramPlanner.TryPlan(new SemanticProgram(requirements), packs["python"],
            out var statements, out error), error);
        var source = SemanticProgramPlanner.Render(statements);
        Assert.Contains("brick_one_entity_x_position_pixels", source, StringComparison.Ordinal);
        Assert.Contains("pygame.draw.rect(", source, StringComparison.Ordinal);
        Assert.Contains("pygame.draw.circle(", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Game_ontology_loads_with_lexical_aliases_typed_relations_and_numeric_data()
    {
        var json = ComposeModel(includeNumericExample: true);
        Assert.True(new SemanticWorldModelLoader().TryLoad(json, out var model, out var error), error);
        var world = model!;
        var reasoner = new SemanticWorldModelReasoner(world);

        Assert.Equal("game", world.FindConcept("play", SemanticConceptKind.Type)?.Id);
        Assert.Equal("player", world.FindConcept("participant", SemanticConceptKind.Type)?.Id);
        Assert.Equal("game-entity", world.FindConcept("game object", SemanticConceptKind.Type)?.Id);
        Assert.True(reasoner.IsSubtypeOf("movement-rule", "game-rule"));
        Assert.True(reasoner.IsSubtypeOf("collision-rule", "game-rule"));
        Assert.True(reasoner.IsSubtypeOf("playing-field", "geometric-object"));
        Assert.True(reasoner.IsInstanceOf("x-axis", "coordinate-axis"));
        Assert.True(reasoner.IsInstanceOf("upward-direction", "movement-direction"));
        Assert.True(reasoner.IsInstanceOf("left-goal-boundary", "goal-boundary"));
        Assert.True(reasoner.IsInstanceOf("center-point", "position-anchor"));
        Assert.True(reasoner.IsInstanceOf("pong", "game"));
        Assert.Contains(reasoner.GetRelations("move-ball-horizontally"), assertion =>
            assertion.Relation == "movement-rule-uses-axis" && assertion.Object == "x-axis");
        Assert.Contains(reasoner.GetRelations("move-ball-horizontally"), assertion =>
            assertion.Relation == "movement-rule-has-direction" && assertion.Object == "positive-direction");
        Assert.Contains(reasoner.GetRelations("ball-wall-collision"), assertion =>
            assertion.Relation == "collision-rule-reverses-axis" && assertion.Object == "y-axis");
        Assert.Contains(reasoner.GetRelations("y-axis"), assertion =>
            assertion.Relation == "coordinate-axis-has-positive-direction" && assertion.Object == "downward-direction");
        Assert.Contains(reasoner.GetRelations("upward-direction"), assertion =>
            assertion.Relation == "movement-direction-opposite" && assertion.Object == "downward-direction");
        Assert.True(world.TryMatchLexeme("two-player paddle-and-ball game", out var game, out _, out _));
        Assert.Equal("pong", game!.Id);
        Assert.Equal(2, reasoner.GetRelations("pong", "game-has-player").Length);
        Assert.Equal(7, reasoner.GetRelations("pong", "game-has-entity").Length);
        Assert.Equal("640", Assert.Single(world.GetDataAssertions("pong-field", "field-width-pixels")).Value);
        Assert.Equal("480", Assert.Single(world.GetDataAssertions("pong-field", "field-height-pixels")).Value);
        Assert.Equal("11", Assert.Single(world.GetDataAssertions("left-score", "winning-score-value")).Value);
        Assert.Equal("5", Assert.Single(world.GetDataAssertions("move-left-paddle-up", "movement-speed-per-frame")).Value);

        var playerRelation = world.FindRelation("game-has-player");
        Assert.NotNull(playerRelation);
        Assert.Equal("game", playerRelation.DomainType);
        Assert.Equal("player", playerRelation.RangeType);
        Assert.Equal(SemanticRelationArgumentKind.Individual, playerRelation.SubjectKind);
        Assert.Equal(SemanticRelationArgumentKind.Individual, playerRelation.ObjectKind);

        Assert.Equal("playing-field", world.FindDataProperty("field-width-pixels")?.DomainType);
        Assert.Equal(SemanticDataValueKind.Number, world.FindDataProperty("field-width-pixels")?.ValueKind);
        Assert.Equal("scoring-rule", world.FindDataProperty("points-awarded-value")?.DomainType);
        Assert.Equal("1", Assert.Single(world.GetDataAssertions("left-goal-scoring", "points-awarded-value")).Value);
        var winningScore = Assert.Single(world.GetDataAssertions("sample-winning-score"));
        Assert.Equal("winning-score-value", winningScore.Property);
        Assert.Equal("11", winningScore.Value);
    }

    private static string ComposeModel(bool includeNumericExample, bool includeBreakout = false)
    {
        var root = FindRepositoryRoot();
        var coreText = File.ReadAllText(Path.Combine(root, "knowledge", "domains", "core.toon"));
        var geometryText = File.ReadAllText(Path.Combine(root, "knowledge", "domains", "geometry.toon"));
        var instrumentsText = File.ReadAllText(Path.Combine(root, "knowledge", "domains", "instruments.toon"));
        var mechanicsText = File.ReadAllText(Path.Combine(root, "knowledge", "domains", "mechanics.toon"));
        var gamesText = File.ReadAllText(Path.Combine(root, "knowledge", "domains", "games.toon"));
        var pongText = File.ReadAllText(Path.Combine(root, "knowledge", "domains", "pong.toon"));
        var breakoutText = includeBreakout
            ? File.ReadAllText(Path.Combine(root, "knowledge", "domains", "breakout.toon"))
            : null;
        var core = JsonNode.Parse(KnowledgeDocumentDecoder.DecodeToJsonIfNeeded(coreText))!.AsObject();
        var geometry = JsonNode.Parse(KnowledgeDocumentDecoder.DecodeToJsonIfNeeded(geometryText))!.AsObject();
        var instruments = JsonNode.Parse(KnowledgeDocumentDecoder.DecodeToJsonIfNeeded(instrumentsText))!.AsObject();
        var mechanics = JsonNode.Parse(KnowledgeDocumentDecoder.DecodeToJsonIfNeeded(mechanicsText))!.AsObject();
        var games = JsonNode.Parse(KnowledgeDocumentDecoder.DecodeToJsonIfNeeded(gamesText))!.AsObject();
        var pong = JsonNode.Parse(KnowledgeDocumentDecoder.DecodeToJsonIfNeeded(pongText))!.AsObject();
        var breakout = breakoutText is null
            ? null
            : JsonNode.Parse(KnowledgeDocumentDecoder.DecodeToJsonIfNeeded(breakoutText))!.AsObject();

        if (includeNumericExample)
        {
            games["concepts"]!.AsArray().Add(new JsonObject
            {
                ["id"] = "sample-winning-score",
                ["label"] = "sample winning score",
                ["kind"] = "individual"
            });
            games["relationAssertions"]!.AsArray().Add(new JsonObject
            {
                ["subject"] = "sample-winning-score",
                ["relation"] = "instance-of",
                ["object"] = "score"
            });
            games["dataAssertions"]!.AsArray().Add(new JsonObject
            {
                ["subject"] = "sample-winning-score",
                ["property"] = "winning-score-value",
                ["value"] = "11"
            });
        }

        var modules = new List<JsonObject> { geometry, instruments, mechanics, games, pong };
        if (breakout is not null)
        {
            modules.Add(breakout);
        }

        foreach (var module in modules)
        {
            foreach (var collection in Collections)
            {
                var destination = core[collection]!.AsArray();
                foreach (var item in module[collection]!.AsArray())
                {
                    destination.Add(item!.DeepClone());
                }
            }
        }

        return core.ToJsonString();
    }

    private static string FindRepositoryRoot()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            for (DirectoryInfo? directory = new(start); directory is not null; directory = directory.Parent)
            {
                if (File.Exists(Path.Combine(directory.FullName, "knowledge", "domains", "games.toon")))
                {
                    return directory.FullName;
                }
            }
        }

        throw new DirectoryNotFoundException("Could not locate the repository root containing games.toon.");
    }
}
