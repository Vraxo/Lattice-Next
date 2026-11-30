using System.Collections.Immutable;
using Lattice.Core.Generation;
using Lattice.Core.Reasoning;
using Xunit;

namespace Lattice.Core.Tests.Generation;

public sealed class SemanticGameRequirementProjectorTests
{
    [Fact]
    public void Projects_numeric_configuration_for_changed_game_entities_and_applies_overrides()
    {
        var profile = new SemanticGameProfile(
            new SemanticConcept("maze-game", "Maze game", SemanticConceptKind.Individual),
            [
                new SemanticRelationAssertion("maze-game", "game-has-player", "crystal-player",
                    new SemanticWorldModelSource("test:player")),
                new SemanticRelationAssertion("maze-game", "game-has-entity", "maze-board",
                    new SemanticWorldModelSource("test:entity"))
            ],
            [
                new SemanticDataAssertion("crystal-player-score", "current-score-value", "2",
                    new SemanticWorldModelSource("test:score")),
                new SemanticDataAssertion("maze-board", "field-width-pixels", "900",
                    new SemanticWorldModelSource("test:width"))
            ]);
        var overrides = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["field-width-pixels"] = "1024"
        };

        Assert.True(SemanticGameRequirementProjector.TryCreate(profile, overrides, out var program, out var error), error);
        var assignments = program!.Requirements.Cast<AssignmentRequirement>().ToDictionary(
            assignment => assignment.VariableName, StringComparer.Ordinal);
        var relationships = Assert.IsType<SemanticListLiteralExpression>(assignments["maze_game_relationships_0"].Value);
        Assert.Contains(relationships.Items.OfType<SemanticRecordLiteralExpression>(), record =>
            record.Entries.Any(entry => entry.Name == "subject" &&
                entry.Value is SemanticTextExpression { Value: "maze-game" }) &&
            record.Entries.Any(entry => entry.Name == "relation" &&
                entry.Value is SemanticTextExpression { Value: "game-has-player" }) &&
            record.Entries.Any(entry => entry.Name == "object" &&
                entry.Value is SemanticTextExpression { Value: "crystal-player" }));
        Assert.Equal("2", Assert.IsType<SemanticNumberExpression>(assignments["crystal_player_score_current_score_value"].Value).Value);
        Assert.Equal("1024", Assert.IsType<SemanticNumberExpression>(assignments["maze_board_field_width_pixels"].Value).Value);

        var languageLoader = new GenerationLanguagePackLoader();
        Assert.True(languageLoader.TryLoadEmbedded(out var packs, out error), error);
        Assert.True(SemanticProgramPlanner.TryPlan(program!, packs["python"], out var statements, out error), error);
        Assert.Contains("maze_game_relationships", SemanticProgramPlanner.Render(statements), StringComparison.Ordinal);
    }

    [Fact]
    public void Rejects_unresolved_nonnumeric_configuration_instead_of_guessing()
    {
        var profile = new SemanticGameProfile(
            new SemanticConcept("other-game", "Other game", SemanticConceptKind.Individual),
            ImmutableArray<SemanticRelationAssertion>.Empty,
            [new SemanticDataAssertion("board", "field-width-pixels", "wide",
                new SemanticWorldModelSource("test:width"))]);

        Assert.False(SemanticGameRequirementProjector.TryCreate(profile, null, out var program, out var error));
        Assert.Null(program);
        Assert.Contains("supported number", error, StringComparison.Ordinal);
    }
}
