using Lattice.Client;
using Lattice.Runtime;
using Xunit;

namespace Lattice.Runtime.Tests;

/// <summary>
/// Frozen short prompts exercise game-profile resolution and semantic projection through the ordinary session
/// entry point. The detailed acceptance request remains covered independently by CanonicalPongGenerationTests.
/// </summary>
public sealed class ShortGamePromptBaselineTests(ITestOutputHelper testOutput)
{
    [Theory]
    [InlineData("Write Pong in Python.")]
    [InlineData("Create a Pong game.")]
    [InlineData("Make a two-player paddle-and-ball game where the first player to 11 wins.")]
    public async Task Frozen_short_game_prompt_generates_from_the_semantic_profile(string request)
    {
        var client = new LatticeRuntimeClient();
        await using var session = await client.CreateSessionAsync();

        var response = await session.SubmitAsync(request);
        var observation = $"{request} => status={response.Status}; " +
            string.Join(" | ", response.Utterances.Select(utterance => $"{utterance.Kind}: {utterance.Message}"));
        testOutput.WriteLine(observation);
        Assert.Equal(LatticeTurnStatus.Completed, response.Status);
        var generated = Assert.Single(response.Utterances);
        Assert.Equal(LatticeUtteranceResultKind.TaskCompleted, generated.Kind);
        Assert.Contains("```python", generated.Message, StringComparison.Ordinal);
        Assert.Contains("def read_game_controls(", generated.Message, StringComparison.Ordinal);
        Assert.Contains("def advance_game_frame(", generated.Message, StringComparison.Ordinal);
        Assert.Contains("def render_game_state(", generated.Message, StringComparison.Ordinal);
        Assert.Contains("pygame.draw.rect(", generated.Message, StringComparison.Ordinal);
        Assert.Contains("pygame.draw.circle(", generated.Message, StringComparison.Ordinal);
        Assert.Contains("def game_window_closed(", generated.Message, StringComparison.Ordinal);
        Assert.Contains("pygame.event.get()", generated.Message, StringComparison.Ordinal);
        Assert.Contains("pygame.time.Clock()", generated.Message, StringComparison.Ordinal);
        Assert.Contains("run_game_frames(", generated.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Game_profile_mention_without_program_creation_intent_does_not_generate_code()
    {
        var client = new LatticeRuntimeClient();
        await using var session = await client.CreateSessionAsync();

        var response = await session.SubmitAsync("Write a short story about Pong.");

        Assert.DoesNotContain(response.Utterances,
            utterance => utterance.Kind == LatticeUtteranceResultKind.TaskCompleted);
    }
}
