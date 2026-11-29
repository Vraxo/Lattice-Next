using Lattice.Core.Generation;
using Xunit;

namespace Lattice.Core.Tests.Generation;

public sealed class CanonicalPongInterpretationTests
{
    [Fact]
    public void Frozen_request_becomes_the_complete_ordered_tree_without_a_game_specific_route()
    {
        var request = FrozenRequest();
        Assert.True(SequenceKnowledgeBaseLoader.TryLoadEmbedded(out var knowledge, out var error), error);
        Assert.True(SequenceInputFactExtractor.TryExtractProgram(knowledge!, request, out var program, out error), error);
        Assert.Equal(15, program!.Requirements.Length);
        Assert.IsType<ImportRequirement>(program.Requirements[0]);
        Assert.Equal("pygame-init", Assert.IsType<CallRequirement>(program.Requirements[1]).ApiContract);
        Assert.Equal("screen", Assert.IsType<AssignmentRequirement>(program.Requirements[2]).VariableName);
        Assert.Equal(new[] { "paddle1_y", "paddle2_y", "ball_x", "ball_y", "ball_dx", "ball_dy", "score1", "score2" },
            program.Requirements.Skip(3).Take(8).Select(requirement => Assert.IsType<AssignmentRequirement>(requirement).VariableName));
        Assert.Equal("frame_clock", Assert.IsType<AssignmentRequirement>(program.Requirements[11]).VariableName);
        Assert.Equal("close_requested", Assert.IsType<AssignmentRequirement>(program.Requirements[12]).VariableName);
        var loop = Assert.IsType<WhileRequirement>(program.Requirements[13]);
        Assert.Equal(24, loop.Body.Length);
        Assert.IsType<IterationRequirement>(loop.Body[0]);
        Assert.IsType<ConditionalRequirement>(loop.Body[1]);
        Assert.Equal("ball_x", Assert.IsType<AssignmentRequirement>(loop.Body[2]).VariableName);
        Assert.Equal("ball_y", Assert.IsType<AssignmentRequirement>(loop.Body[3]).VariableName);
        foreach (var requirement in loop.Body.Skip(4).Take(12))
        {
            Assert.IsType<ConditionalRequirement>(requirement);
        }
        Assert.Equal(new[] { "pygame-surface-fill", "pygame-draw-rectangle-dimensions", "pygame-draw-rectangle-dimensions",
                "pygame-draw-circle-dimensions", "pygame-draw-rectangle-dimensions", "pygame-draw-rectangle-dimensions", "pygame-present", "pygame-tick" },
            loop.Body.Skip(16).Select(requirement => Assert.IsType<CallRequirement>(requirement).ApiContract));
        Assert.Equal("pygame-quit", Assert.IsType<CallRequirement>(program.Requirements[14]).ApiContract);
        Assert.True(new GenerationLanguagePackLoader().TryLoadEmbedded(out var packs, out error), error);
        Assert.True(SequenceInputFactExtractor.TryExtract(knowledge!, request, out var facts, out error), error);
        Assert.True(SemanticProgramPlanner.TryGenerateProgram(facts, packs["python"], out var code, out _, out error), error);
        Assert.Contains("while score1 < 11 and score2 < 11:", code, StringComparison.Ordinal);
        Assert.EndsWith("pygame.quit()", code, StringComparison.Ordinal);
    }

    private static string FrozenRequest()
    {
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "pong-acceptance.md"));
        return text.Split("```text", StringSplitOptions.None)[1].Split("```", StringSplitOptions.None)[0].Trim();
    }
}
