using System.Collections.Immutable;
using Lattice.Core.Generation;
using Xunit;

namespace Lattice.Core.Tests.Generation;

public sealed class CancellationInterpretationTests
{
    [Fact]
    public void Canonical_close_action_checks_notifications_before_work_and_cleans_up_after_the_loop()
    {
        var (program, code) = Interpret("Write a Python program using Pygame. Set frame to 0 then while frame is less than 2 then set frame to frame + 1. End repetition. Print frame. Close the window at any time to quit the game.");
        var flag = Assert.IsType<AssignmentRequirement>(program.Requirements[2]);
        Assert.Equal("close_requested", flag.VariableName);
        var loop = Assert.IsType<WhileRequirement>(program.Requirements[3]);
        var notifications = Assert.IsType<IterationRequirement>(loop.Body[0]);
        Assert.Equal("pygame-events", Assert.IsType<SemanticApiExpression>(notifications.Source).Contract);
        Assert.IsType<ConditionalRequirement>(loop.Body[1]);
        Assert.IsType<AssignmentRequirement>(loop.Body[2]);
        Assert.Equal("pygame-quit", Assert.IsType<CallRequirement>(program.Requirements[4]).ApiContract);
        Assert.Contains("pygame.quit()\nprint(frame)", code, StringComparison.Ordinal);
        Assert.Contains("            break", code, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Write a Python program using Pygame. Close the window at any time to quit.")]
    [InlineData("Write a Python program using Pygame. Set close_requested to 1 and set frame to 0 then while frame is less than 2 then set frame to frame + 1. Close the window at any time to quit.")]
    [InlineData("Write a Python program using Pygame. Set frame to 0 then while frame is less than 2 then set frame to frame + 1. End repetition. While frame is less than 3 then set frame to frame + 1. End repetition. Close the window at any time to quit.")]
    [InlineData("Write a Python program using Pygame. Set frame to 0 then while frame is less than 2 then set frame to frame + 1. Close the window at any time to quit. Close the window at any time to quit.")]
    public void Rejects_missing_ambiguous_or_conflicting_cancellation_context(string request)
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
    public void Cancellation_projection_uses_alternate_contracts_without_a_library_branch()
    {
        Assert.True(SequenceKnowledgeBaseLoader.TryLoadEmbedded(out var knowledge, out var error), error);
        var original = Assert.Single(knowledge!.InputRules, rule => rule.Id == "capture-pygame-window-close-cancellation");
        var replacements = new Dictionary<string, string>
        {
            ["source"] = "notifications", ["signal"] = "stop-signal", ["cleanup"] = "release-resource",
            ["member"] = "kind", ["item"] = "message", ["flag"] = "cancelled"
        };
        var custom = original with
        {
            MatchTokens = ["cancel", "on", "signal"], RequiredAnySequences = [],
            Captures = original.Captures.Select(capture => capture with { LiteralValue = replacements[capture.ValueId] }).ToImmutableArray()
        };
        var rules = knowledge with { InputRules = knowledge.InputRules.Remove(original).Add(custom) };
        Assert.True(SequenceInputFactExtractor.TryExtract(rules,
            "Write a Python program. Set count to 0 then while count is less than 2 then set count to count + 1. Cancel on signal.",
            out var facts, out error), error);
        var pack = Pack();
        pack = pack with { ApiExpressionFormats = pack.ApiExpressionFormats
            .Add(new GenerationApiExpressionFormat("notifications", "notifications()"))
            .Add(new GenerationApiExpressionFormat("stop-signal", "STOP"))
            .Add(new GenerationApiExpressionFormat("release-resource", "release()")) };
        Assert.True(SemanticProgramPlanner.TryGenerateProgram(facts, pack, out var code, out _, out error), error);
        Assert.Contains("for message in notifications():", code, StringComparison.Ordinal);
        Assert.Contains("if message.kind == STOP:", code, StringComparison.Ordinal);
        Assert.Contains("release()", code, StringComparison.Ordinal);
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
