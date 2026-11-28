using System.Collections.Immutable;
using Lattice.Core.Generation;
using Xunit;

namespace Lattice.Core.Tests.Generation;

public sealed class RepetitionHookInterpretationTests
{
    [Theory]
    [InlineData("60")]
    [InlineData("30")]
    [InlineData("20 + 5")]
    public void Global_frame_rate_creates_one_resource_before_the_loop_and_ticks_after_its_body(string rate)
    {
        var (program, code) = Interpret($"Write a Python program using Pygame. Run the animation at {rate} frames per second. Set frame to 0 then while frame is less than 2 then set frame to frame + 1. End repetition. Print frame.");
        var setup = Assert.IsType<AssignmentRequirement>(program.Requirements[2]);
        Assert.Equal("frame_clock", setup.VariableName);
        Assert.Equal("pygame-clock", Assert.IsType<SemanticApiExpression>(setup.Value).Contract);
        var loop = Assert.IsType<WhileRequirement>(program.Requirements[3]);
        Assert.IsType<AssignmentRequirement>(loop.Body[0]);
        var tick = Assert.IsType<CallRequirement>(loop.Body[1]);
        Assert.Equal("pygame-tick", tick.ApiContract);
        Assert.Equal(new SemanticNameExpression("frame_clock"), tick.Arguments[0]);
        Assert.Contains($"    frame = frame + 1\n    (frame_clock).tick({rate})\nprint(frame)", code, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Write a Python program using Pygame. Run at 60 frames per second. Set count to 0 then print count.")]
    [InlineData("Write a Python program using Pygame. Run at 60 frames per second. Set count to 0 then while count is less than 1 then set count to count + 1. End repetition. While count is less than 2 then set count to count + 1. End repetition.")]
    [InlineData("Write a Python program using Pygame. Run at 60 frames per second then run at 30 frames per second. Set count to 0 then while count is less than 2 then set count to count + 1.")]
    [InlineData("Write a Python program using Pygame. Run at 60 frames per second. Set frame_clock to 7 and set count to 0 then while count is less than 2 then set count to count + 1.")]
    [InlineData("Write a Python program using Pygame. Run at missing frames per second. Set count to 0 then while count is less than 2 then set count to count + 1.")]
    public void Rejects_missing_or_ambiguous_loop_context_conflicts_and_unavailable_values(string request)
    {
        Assert.True(SequenceKnowledgeBaseLoader.TryLoadEmbedded(out var knowledge, out var error), error);
        if (!SequenceInputFactExtractor.TryExtract(knowledge!, request, out var facts, out error))
        {
            Assert.False(string.IsNullOrWhiteSpace(error));
            return;
        }
        Assert.False(SemanticProgramPlanner.TryGenerateProgram(facts, Pack(), out var code, out _, out _));
        Assert.Empty(code);
    }

    [Fact]
    public void Hook_projection_uses_declared_contracts_not_library_identity()
    {
        Assert.True(SequenceKnowledgeBaseLoader.TryLoadEmbedded(out var knowledge, out var error), error);
        var original = Assert.Single(knowledge!.InputRules, rule => rule.Id == "capture-pygame-requested-frame-rate");
        var alternate = original with
        {
            MatchTokens = ["sample", "every"], FollowingMatchTokens = [], RequiredAnySequences = [],
            Captures = original.Captures.Select(capture => capture.ValueId switch
            {
                "factory" => capture with { LiteralValue = "sample-resource" },
                "contract" => capture with { LiteralValue = "sample-consumer" },
                "resource" => capture with { LiteralValue = "sample_resource" },
                _ => capture
            }).ToImmutableArray()
        };
        var custom = knowledge with { InputRules = knowledge.InputRules.Remove(original).Add(alternate) };
        Assert.True(SequenceInputFactExtractor.TryExtract(custom,
            "Write a Python program. Sample every 7 frames. Set count to 0 then while count is less than 2 then set count to count + 1.",
            out var facts, out error), error);
        var pack = Pack();
        pack = pack with { ApiExpressionFormats = pack.ApiExpressionFormats
            .Add(new GenerationApiExpressionFormat("sample-resource", "new_resource()"))
            .Add(new GenerationApiExpressionFormat("sample-consumer", "consume({0}, {1})") { ArgumentCount = 2 }) };
        Assert.True(SemanticProgramPlanner.TryGenerateProgram(facts, pack, out var code, out _, out error), error);
        Assert.Contains("sample_resource = new_resource()", code, StringComparison.Ordinal);
        Assert.Contains("    consume(sample_resource, 7)", code, StringComparison.Ordinal);
        Assert.DoesNotContain("pygame", code, StringComparison.Ordinal);
    }

    private static (SemanticProgram Program, string Code) Interpret(string request)
    {
        Assert.True(SequenceKnowledgeBaseLoader.TryLoadEmbedded(out var knowledge, out var error), error);
        Assert.True(SequenceInputFactExtractor.TryExtractProgram(knowledge!, request, out var program, out error), error);
        Assert.True(SequenceInputFactExtractor.TryExtract(knowledge!, request, out var facts, out error), error);
        Assert.True(SemanticProgramPlanner.TryGenerateProgram(facts, Pack(), out var code, out _, out error), error);
        return (Assert.IsType<SemanticProgram>(program), code);
    }

    private static GenerationLanguagePack Pack()
    {
        Assert.True(new GenerationLanguagePackLoader().TryLoadEmbedded(out var packs, out var error), error);
        return packs["python"];
    }
}
