using System.Diagnostics;
using Lattice.Client;
using Lattice.Runtime;
using Xunit;

namespace Lattice.Runtime.Tests;

public sealed class CanonicalPongGenerationTests
{
    [Fact]
    public async Task Frozen_request_executes_unchanged_with_deterministic_frames_rendering_and_close()
    {
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "pong-acceptance.md"));
        var request = text.Split("```text", StringSplitOptions.None)[1].Split("```", StringSplitOptions.None)[0].Trim();
        var code = await Generate(request);
        var runner = """
            import sys, pygame
            state = {}
            frames = []
            reads = []
            clocks = []
            cleanup = []
            original_quit = pygame.quit
            def quit():
                cleanup.append(True)
                original_quit()
            def events():
                reads.append(True)
                return [pygame.event.Event(pygame.QUIT)] if len(reads) == 4 else []
            class Clock:
                def __init__(self):
                    clocks.append(True)
                def tick(self, rate):
                    assert rate == 60, rate
                    surface = state['screen']
                    assert surface.get_size() == (640, 480)
                    x, y = state['ball_x'], state['ball_y']
                    assert sum(surface.get_at((x, y))[:3]) == 765
                    assert sum(surface.get_at((20, 210))[:3]) == 765
                    assert sum(surface.get_at((0, 0))[:3]) == 0
                    frames.append((x, y, state['paddle1_y'], state['paddle2_y'], state['score1'], state['score2']))
                    return 16
            pygame.event.get = events
            pygame.key.get_pressed = lambda: {pygame.K_w: False, pygame.K_s: False, pygame.K_UP: False, pygame.K_DOWN: False}
            pygame.time.Clock = Clock
            pygame.quit = quit
            exec(compile(sys.argv[1], '<generated>', 'exec'), state)
            assert frames == [(324, 243, 210, 210, 0, 0), (328, 246, 210, 210, 0, 0), (332, 249, 210, 210, 0, 0)], frames
            assert len(reads) == 4 and len(clocks) == 1 and len(cleanup) == 1
            assert not pygame.get_init()
            """;
        await Execute(code, string.Empty, runner);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Full_request_controls_and_changed_values_drive_the_actual_generated_program(bool changed)
    {
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "pong-acceptance.md"));
        var request = text.Split("```text", StringSplitOptions.None)[1].Split("```", StringSplitOptions.None)[0].Trim();
        if (changed)
        {
            // Change the user request, never the emitted source.
            request = request.Replace("Write a Python program", "Create a Python program", StringComparison.Ordinal)
                .Replace("640", "800", StringComparison.Ordinal).Replace("480", "600", StringComparison.Ordinal)
                .Replace("320", "400", StringComparison.Ordinal).Replace("240", "300", StringComparison.Ordinal)
                .Replace("210", "250", StringComparison.Ordinal)
                .Replace("ball_dx to 4", "ball_dx to 6", StringComparison.Ordinal)
                .Replace("ball_dy to 3", "ball_dy to 2", StringComparison.Ordinal)
                .Replace(" - 5", " - 7", StringComparison.Ordinal).Replace(" + 5", " + 7", StringComparison.Ordinal)
                .Replace("60 frames", "30 frames", StringComparison.Ordinal)
                .Replace("paddle1_y", "left_y", StringComparison.Ordinal).Replace("paddle2_y", "right_y", StringComparison.Ordinal)
                .Replace("ball_x", "orb_x", StringComparison.Ordinal).Replace("ball_y", "orb_y", StringComparison.Ordinal)
                .Replace("screen", "canvas", StringComparison.Ordinal)
                .Replace("tall, and run", "tall saving result as canvas. Run", StringComparison.Ordinal)
                .Replace("W key", "TEMPKEY key", StringComparison.Ordinal).Replace("S key", "W key", StringComparison.Ordinal).Replace("TEMPKEY key", "S key", StringComparison.Ordinal)
                .Replace("up arrow key", "TEMPARROW key", StringComparison.Ordinal).Replace("down arrow key", "up arrow key", StringComparison.Ordinal).Replace("TEMPARROW key", "down arrow key", StringComparison.Ordinal);
            // Natural drawing wording intentionally targets screen; use explicit request-bound API arguments
            // for the renamed destination rather than rewriting generated calls.
            request = request.Replace("Draw the left paddle as a white rectangle at x 20 and y left_y with width 10 and height 60.",
                    "Invoke api pygame-draw-rectangle with arguments (canvas, 'white', [20, left_y, 10, 60]).", StringComparison.Ordinal)
                .Replace("Draw the right paddle as a white rectangle at x 610 and y right_y with width 10 and height 60.",
                    "Invoke api pygame-draw-rectangle with arguments (canvas, 'white', [610, right_y, 10, 60]).", StringComparison.Ordinal)
                .Replace("Draw the ball as a white circle at x orb_x and y orb_y with radius 8.",
                    "Invoke api pygame-draw-circle with arguments (canvas, 'white', [orb_x, orb_y], 8).", StringComparison.Ordinal)
                .Replace("Draw score1 as a white rectangle at x 10 and y 10 with width score1 * 8 and height 10.",
                    "Invoke api pygame-draw-rectangle with arguments (canvas, 'white', [10, 10, score1 * 8, 10]).", StringComparison.Ordinal)
                .Replace("Draw score2 as a white rectangle at x 10 and y 30 with width score2 * 8 and height 10.",
                    "Invoke api pygame-draw-rectangle with arguments (canvas, 'white', [10, 30, score2 * 8, 10]).", StringComparison.Ordinal);
        }
        var code = await Generate(request);
        var header = changed
            ? "left='left_y'; right='right_y'; xname='orb_x'; yname='orb_y'; surface='canvas'; width=800; height=600; initial=250; step=7; x0=400; y0=300; dx=6; dy=2; rate=30; swapped=True\n"
            : "left='paddle1_y'; right='paddle2_y'; xname='ball_x'; yname='ball_y'; surface='screen'; width=640; height=480; initial=210; step=5; x0=320; y0=240; dx=4; dy=3; rate=60; swapped=False\n";
        var runner = header + """
            import sys, pygame
            state = {}
            frames = []
            polls = []
            presentations = []
            cleanup = []
            original_quit = pygame.quit
            def quit():
                cleanup.append(True)
                original_quit()
            def events():
                polls.append(True)
                return [pygame.event.Event(pygame.QUIT)] if len(polls) == 4 else []
            def keys():
                # All four controls are exercised, including simultaneous and opposing directions.
                down = [{pygame.K_w, pygame.K_UP}, {pygame.K_s, pygame.K_DOWN}, {pygame.K_w, pygame.K_DOWN}][len(frames)]
                return {key: key in down for key in [pygame.K_w, pygame.K_s, pygame.K_UP, pygame.K_DOWN]}
            original_flip = pygame.display.flip
            def flip():
                presentations.append(True)
                original_flip()
            class Clock:
                def tick(self, requested):
                    assert requested == rate
                    target = state[surface]
                    assert target.get_size() == (width, height)
                    px, py = state[xname], state[yname]
                    assert sum(target.get_at((px, py))[:3]) == 765
                    assert sum(target.get_at((20, state[left]))[:3]) == 765
                    assert sum(target.get_at((610, state[right]))[:3]) == 765
                    frames.append((state[left], state[right], px, py))
                    return 16
            pygame.key.get_pressed = keys
            pygame.event.get = events
            pygame.time.Clock = Clock
            pygame.quit = quit
            pygame.display.flip = flip
            exec(compile(sys.argv[1], '<generated>', 'exec'), state)
            sign = 1 if swapped else -1
            expected = [(initial + sign*step, initial + sign*step, x0+dx, y0+dy),
                        (initial, initial, x0+2*dx, y0+2*dy),
                        (initial + sign*step, initial - sign*step, x0+3*dx, y0+3*dy)]
            assert frames == expected, (frames, expected)
            assert len(polls) == 4 and len(presentations) == 3 and len(cleanup) == 1
            assert not pygame.get_init()
            """;
        await Execute(code, string.Empty, runner);
    }

    [Theory]
    // x, y, dx, dy, initial scores; expected x, y, dx, dy, scores, and optional winner.
    [InlineData(320, 9, 4, -3, 0, 0, 324, 6, 4, 3, 0, 0, "")]
    [InlineData(320, 1, 4, 3, 0, 0, 324, 4, 4, 3, 0, 0, "")]
    [InlineData(320, 471, 4, 3, 0, 0, 324, 474, 4, -3, 0, 0, "")]
    [InlineData(320, 479, 4, -3, 0, 0, 324, 476, 4, -3, 0, 0, "")]
    [InlineData(39, 230, -4, 3, 0, 0, 35, 233, 4, 3, 0, 0, "")]
    [InlineData(601, 230, 4, 3, 0, 0, 605, 233, -4, 3, 0, 0, "")]
    [InlineData(39, 100, -4, 3, 0, 0, 35, 103, -4, 3, 0, 0, "")]
    [InlineData(601, 100, 4, 3, 0, 0, 605, 103, 4, 3, 0, 0, "")]
    [InlineData(30, 230, 4, 3, 0, 0, 34, 233, 4, 3, 0, 0, "")]
    [InlineData(610, 230, -4, 3, 0, 0, 606, 233, -4, 3, 0, 0, "")]
    [InlineData(34, 199, 4, 3, 0, 0, 38, 202, 4, 3, 0, 0, "")]
    [InlineData(33, 206, 4, 3, 0, 0, 37, 209, -4, 3, 0, 0, "")]
    [InlineData(1, 100, -4, 3, 0, 0, 320, 240, -4, 3, 0, 1, "")]
    [InlineData(639, 100, 4, 3, 0, 0, 320, 240, 4, 3, 1, 0, "")]
    [InlineData(639, 100, 4, 3, 10, 0, 320, 240, 4, 3, 11, 0, "player one wins")]
    [InlineData(1, 100, -4, 3, 0, 10, 320, 240, -4, 3, 0, 11, "player two wins")]
    public async Task Full_request_executes_collision_scoring_reset_and_winning_behaviors(
        int x, int y, int dx, int dy, int score1, int score2,
        int expectedX, int expectedY, int expectedDx, int expectedDy, int expectedScore1, int expectedScore2, string winner)
    {
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "pong-acceptance.md"));
        var request = text.Split("```text", StringSplitOptions.None)[1].Split("```", StringSplitOptions.None)[0].Trim();
        // Only the initial-state paragraph changes. Collision/reset/action wording remains frozen.
        var boundary = request.IndexOf("The player controls", StringComparison.Ordinal);
        Assert.True(boundary > 0);
        var initial = request[..boundary]
            .Replace("set ball_x to 320", $"set ball_x to {x}", StringComparison.Ordinal)
            .Replace("set ball_y to 240", $"set ball_y to {y}", StringComparison.Ordinal)
            .Replace("set ball_dx to 4", $"set ball_dx to {dx}", StringComparison.Ordinal)
            .Replace("set ball_dy to 3", $"set ball_dy to {dy}", StringComparison.Ordinal)
            .Replace("set score1 to 0", $"set score1 to {score1}", StringComparison.Ordinal)
            .Replace("set score2 to 0", $"set score2 to {score2}", StringComparison.Ordinal);
        var code = await Generate(initial + request[boundary..]);
        var header = $"expected=({expectedX}, {expectedY}, {expectedDx}, {expectedDy}, {expectedScore1}, {expectedScore2})\nwinning={(winner.Length > 0 ? "True" : "False")}\n";
        var runner = header + """
            import sys, pygame
            state = {}
            frames = []
            polls = []
            cleanup = []
            original_quit = pygame.quit
            def quit():
                cleanup.append(True)
                original_quit()
            def events():
                polls.append(True)
                return [pygame.event.Event(pygame.QUIT)] if len(polls) > 1 else []
            def check_bar(surface, score, y):
                if score:
                    assert sum(surface.get_at((10, y))[:3]) == 765
                    assert sum(surface.get_at((10 + score*8 - 1, y))[:3]) == 765
                assert sum(surface.get_at((10 + score*8, y))[:3]) == 0
            class Clock:
                def tick(self, rate):
                    assert rate == 60
                    observed = tuple(state[name] for name in ['ball_x','ball_y','ball_dx','ball_dy','score1','score2'])
                    assert observed == expected, (observed, expected)
                    surface = state['screen']
                    check_bar(surface, state['score1'], 10)
                    check_bar(surface, state['score2'], 30)
                    frames.append(observed)
                    return 16
            pygame.event.get = events
            pygame.key.get_pressed = lambda: {pygame.K_w: False, pygame.K_s: False, pygame.K_UP: False, pygame.K_DOWN: False}
            pygame.time.Clock = Clock
            pygame.quit = quit
            exec(compile(sys.argv[1], '<generated>', 'exec'), state)
            assert frames == [expected], frames
            assert len(polls) == (1 if winning else 2), polls
            assert cleanup == [True] and not pygame.get_init()
            """;
        await Execute(code, winner.Length > 0 ? winner + "\n" : string.Empty, runner);
    }

    [Fact]
    public async Task Task_identity_does_not_select_or_change_the_generated_solution()
    {
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "pong-acceptance.md"));
        var request = text.Split("```text", StringSplitOptions.None)[1].Split("```", StringSplitOptions.None)[0].Trim();
        var withoutIdentity = request.Replace(" that plays Pong", string.Empty, StringComparison.Ordinal);
        Assert.NotEqual(request, withoutIdentity);
        Assert.Equal(await Generate(request), await Generate(withoutIdentity));
    }

    private static async Task<string> Generate(string request)
    {
        var client = new LatticeRuntimeClient();
        await using var session = await client.CreateSessionAsync();
        var response = await session.SubmitAsync(request);
        Assert.Equal(LatticeTurnStatus.Completed, response.Status);
        var utterance = Assert.Single(response.Utterances);
        Assert.Equal(LatticeUtteranceResultKind.TaskCompleted, utterance.Kind);
        var fence = new string('`', 3);
        var lines = utterance.Message!.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var start = Array.IndexOf(lines, fence + "python");
        var end = Array.IndexOf(lines, fence, start + 1);
        Assert.True(start >= 0 && end > start);
        var code = string.Join('\n', lines[(start + 1)..end]);
        return code;
    }

    private static async Task Execute(string code, string expected, string? runner = null)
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
        info.ArgumentList.Add(runner ?? code);
        if (runner is not null)
        {
            info.ArgumentList.Add(code);
        }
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
