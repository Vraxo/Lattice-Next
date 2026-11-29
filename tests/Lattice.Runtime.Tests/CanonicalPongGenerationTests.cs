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
