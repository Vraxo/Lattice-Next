using Lattice.Client;
using Lattice.Runtime;
using Xunit;

namespace Lattice.Runtime.Tests;

/// <summary>
/// Baseline for the frozen short prompts. These go through the ordinary session entry point and must not
/// produce code until generic game knowledge and projection are implemented. The detailed acceptance request
/// remains covered independently by CanonicalPongGenerationTests.
/// </summary>
public sealed class ShortGamePromptBaselineTests(ITestOutputHelper testOutput)
{
    [Theory]
    [InlineData("Write Pong in Python.")]
    [InlineData("Create a Pong game.")]
    [InlineData("Make a two-player paddle-and-ball game where the first player to 11 wins.")]
    public async Task Frozen_short_game_prompt_does_not_generate_a_program_at_baseline(string request)
    {
        var client = new LatticeRuntimeClient();
        await using var session = await client.CreateSessionAsync();

        var response = await session.SubmitAsync(request);
        var observation = $"{request} => status={response.Status}; " +
            string.Join(" | ", response.Utterances.Select(utterance => $"{utterance.Kind}: {utterance.Message}"));
        testOutput.WriteLine(observation);
        Assert.Equal(LatticeTurnStatus.Rejected, response.Status);
        Assert.Empty(response.Utterances);

        var generatedPrograms = response.Utterances
            .Where(utterance => utterance.Kind == LatticeUtteranceResultKind.TaskCompleted)
            .ToArray();
        Assert.True(generatedPrograms.Length == 0,
            $"Baseline unexpectedly generated code for '{request}'. Status: {response.Status}; " +
            $"utterances: {string.Join(" | ", response.Utterances.Select(utterance => utterance.Kind + ": " + utterance.Message))}");
    }
}
