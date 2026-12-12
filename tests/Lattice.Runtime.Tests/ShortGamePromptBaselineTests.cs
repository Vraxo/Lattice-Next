using System.Diagnostics;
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
        var artifact = Assert.IsType<LatticeGeneratedArtifact>(generated.GeneratedArtifact);
        Assert.Equal("pong.py", artifact.SuggestedFileName);
        Assert.Equal("python", artifact.Language);
        Assert.Equal(ExtractProgram(generated), artifact.Content);
        Assert.DoesNotContain("pong_relationships_", artifact.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("ball-crosses-left-goal", artifact.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("interaction-involves-entity", artifact.Content, StringComparison.Ordinal);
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

        await Execute(ExtractProgram(generated), "", """
            import sys, pygame
            state = {}
            event_reads = []
            frame_rates = []
            observed = {}
            def events():
                event_reads.append(True)
                return [pygame.event.Event(pygame.QUIT)] if len(event_reads) == 2 else []
            pygame.event.get = events
            pygame.key.get_pressed = lambda: {
                pygame.K_w: True, pygame.K_s: False,
                pygame.K_UP: False, pygame.K_DOWN: False
            }
            class Clock:
                def tick(self, frame_rate):
                    frame_rates.append(frame_rate)
                    screen = state['screen']
                    observed['size'] = screen.get_size()
                    observed['ball'] = sum(screen.get_at((324, 243))[:3])
                    observed['left'] = sum(screen.get_at((20, 205))[:3])
                    observed['right'] = sum(screen.get_at((610, 210))[:3])
                    observed['background'] = sum(screen.get_at((0, 0))[:3])
                    return 16
            pygame.time.Clock = Clock
            exec(compile(sys.argv[1], '<short-game>', 'exec'), state)
            final_state = state['final_game_state']
            assert final_state['pong_ball_entity_x_position_pixels'] == 324, final_state
            assert final_state['pong_ball_entity_y_position_pixels'] == 243, final_state
            assert final_state['left_paddle_entity_y_position_pixels'] == 205, final_state
            assert observed['size'] == (640, 480), observed
            assert observed['ball'] == 765, observed
            assert observed['left'] == 765, observed
            assert observed['right'] == 765, observed
            assert observed['background'] == 0, observed
            assert frame_rates == [60], frame_rates
            assert len(event_reads) == 2, event_reads
            assert not pygame.get_init()
            """);
    }

    [Theory]
    [InlineData(34, 199, 38, 202, 4)]
    [InlineData(33, 206, 37, 209, -4)]
    public async Task Generated_game_uses_exact_circle_rectangle_contact_geometry(
        int initialX,
        int initialY,
        int expectedX,
        int expectedY,
        int expectedHorizontalVelocity)
    {
        var client = new LatticeRuntimeClient();
        await using var session = await client.CreateSessionAsync();
        var response = await session.SubmitAsync("Create a Pong game.");
        var generated = Assert.Single(response.Utterances);
        Assert.Equal(LatticeUtteranceResultKind.TaskCompleted, generated.Kind);

        await Execute(ExtractProgram(generated), "", $$"""
            import sys, pygame
            state = {}
            event_reads = []
            def events():
                event_reads.append(True)
                if len(event_reads) == 1:
                    state['pong_ball_entity_x_position_pixels'] = {{initialX}}
                    state['pong_ball_entity_y_position_pixels'] = {{initialY}}
                return [pygame.event.Event(pygame.QUIT)] if len(event_reads) == 2 else []
            pygame.event.get = events
            pygame.key.get_pressed = lambda: {
                pygame.K_w: False, pygame.K_s: False,
                pygame.K_UP: False, pygame.K_DOWN: False
            }
            class Clock:
                def tick(self, frame_rate):
                    assert frame_rate == 60, frame_rate
                    return 16
            pygame.time.Clock = Clock
            exec(compile(sys.argv[1], '<circle-rectangle-contact>', 'exec'), state)
            final_state = state['final_game_state']
            assert final_state['pong_ball_entity_x_position_pixels'] == {{expectedX}}, final_state
            assert final_state['pong_ball_entity_y_position_pixels'] == {{expectedY}}, final_state
            assert final_state['pong_ball_x_axis_velocity_per_frame'] == {{expectedHorizontalVelocity}}, final_state
            assert final_state['pong_ball_y_axis_velocity_per_frame'] == 3, final_state
            assert len(event_reads) == 2, event_reads
            assert not pygame.get_init()
            """);
    }

    [Theory]
    [InlineData("Create a Pong game with the ball y position to 8.", "pong_ball_entity_y_position_pixels", 11,
        "pong_ball_y_axis_velocity_per_frame", -3, 2)]
    [InlineData("Create a Pong game with the ball x position to 0; first player to 1 wins.",
        "right_score_current_score_value", 1, "pong_ball_entity_x_position_pixels", 4, 1)]
    public async Task Generated_game_applies_entity_overrides_to_wall_collision_and_winning(
        string request,
        string firstStateName,
        int firstExpected,
        string secondStateName,
        int secondExpected,
        int expectedEventReads)
    {
        var client = new LatticeRuntimeClient();
        await using var session = await client.CreateSessionAsync();
        var response = await session.SubmitAsync(request);
        var generated = Assert.Single(response.Utterances);
        Assert.Equal(LatticeUtteranceResultKind.TaskCompleted, generated.Kind);

        await Execute(ExtractProgram(generated), "", $$"""
            import sys, pygame
            state = {}
            event_reads = []
            def events():
                event_reads.append(True)
                return [pygame.event.Event(pygame.QUIT)] if len(event_reads) == 2 else []
            pygame.event.get = events
            pygame.key.get_pressed = lambda: {
                pygame.K_w: False, pygame.K_s: False,
                pygame.K_UP: False, pygame.K_DOWN: False
            }
            class Clock:
                def tick(self, frame_rate):
                    assert frame_rate == 60, frame_rate
                    return 16
            pygame.time.Clock = Clock
            exec(compile(sys.argv[1], '<game-override>', 'exec'), state)
            final_state = state['final_game_state']
            assert final_state['{{firstStateName}}'] == {{firstExpected}}, final_state
            assert final_state['{{secondStateName}}'] == {{secondExpected}}, final_state
            assert len(event_reads) == {{expectedEventReads}}, event_reads
            assert not pygame.get_init()
            """);
    }

    [Fact]
    public async Task Explicit_declared_control_override_changes_the_generated_input_behavior()
    {
        var client = new LatticeRuntimeClient();
        await using var session = await client.CreateSessionAsync();
        var response = await session.SubmitAsync(
            "Create a Pong game and change left-up-control to up-arrow-key.");
        var generated = Assert.Single(response.Utterances);
        Assert.Equal(LatticeUtteranceResultKind.TaskCompleted, generated.Kind);

        await Execute(ExtractProgram(generated), "", """
            import sys, pygame
            state = {}
            event_reads = []
            def events():
                event_reads.append(True)
                return [pygame.event.Event(pygame.QUIT)] if len(event_reads) == 2 else []
            pygame.event.get = events
            pygame.key.get_pressed = lambda: {
                pygame.K_w: False, pygame.K_s: False,
                pygame.K_UP: True, pygame.K_DOWN: False
            }
            class Clock:
                def tick(self, frame_rate):
                    assert frame_rate == 60
                    return 16
            pygame.time.Clock = Clock
            exec(compile(sys.argv[1], '<control-override>', 'exec'), state)
            final_state = state['final_game_state']
            assert final_state['left_paddle_entity_y_position_pixels'] == 205, final_state
            assert final_state['right_paddle_entity_y_position_pixels'] == 205, final_state
            assert len(event_reads) == 2, event_reads
            assert not pygame.get_init()
            """);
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

    private static string ExtractProgram(LatticeUtteranceResult utterance)
    {
        var lines = utterance.Message!.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var start = Array.IndexOf(lines, "```python");
        var end = Array.IndexOf(lines, "```", start + 1);
        Assert.True(start >= 0 && end > start);
        return string.Join('\n', lines[(start + 1)..end]);
    }

    private static async Task Execute(string code, string expected, string runner)
    {
        var info = new ProcessStartInfo(OperatingSystem.IsWindows() ? "python" : "python3")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        info.Environment["SDL_VIDEODRIVER"] = "dummy";
        info.Environment["SDL_AUDIODRIVER"] = "dummy";
        info.Environment["PYGAME_HIDE_SUPPORT_PROMPT"] = "1";
        info.ArgumentList.Add("-c");
        info.ArgumentList.Add(runner);
        info.ArgumentList.Add(code);
        using var process = Process.Start(info);
        Assert.NotNull(process);
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync(CancellationToken.None);
            }
        }

        Assert.True(process.ExitCode == 0, await errors);
        Assert.Equal(expected, (await output).Replace("\r\n", "\n", StringComparison.Ordinal));
    }
}
