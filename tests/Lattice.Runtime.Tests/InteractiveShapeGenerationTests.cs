using System.Diagnostics;
using Lattice.Client;
using Lattice.Runtime;
using Xunit;

namespace Lattice.Runtime.Tests;

public sealed class InteractiveShapeGenerationTests
{
    [Theory]
    [InlineData("W", "S", "w", "s", 96, 64, 20, 3, 45, "white", false)]
    [InlineData("up arrow", "down arrow", "UP", "DOWN", 120, 80, 30, 5, 30, "red", true)]
    public async Task Smaller_interactive_request_reuses_existing_knowledge_without_new_rules(
        string negativeKey, string positiveKey, string negativeCode, string positiveCode,
        int width, int height, int initial, int speed, int rate, string color, bool circle)
    {
        var drawing = circle
            ? $"Draw marker as a {color} circle at x xpos and y 20 with radius 4."
            : $"Draw marker as a {color} rectangle at x xpos and y 20 with width 8 and height 10.";
        var request = $"Create a Python program using Pygame. Initialize Pygame, open a window that is {width} wide and {height} tall, and run the animation at {rate} frames per second. " +
            $"Set xpos to {initial} and set frame to 0 then while frame is less than 5 then set frame to frame + 1. " +
            $"While the {negativeKey} key is held, set xpos to xpos - {speed}. While the {positiveKey} key is held, set xpos to xpos + {speed}. " +
            $"Clear the screen to black. {drawing} Present the frame. End repetition. Close the window at any time to quit the animation.";
        var code = await Generate(request);
        Assert.DoesNotContain("ball_", code, StringComparison.Ordinal);
        Assert.DoesNotContain("paddle", code, StringComparison.Ordinal);
        Assert.DoesNotContain("score", code, StringComparison.Ordinal);
        var header = $"width={width}; height={height}; initial={initial}; speed={speed}; rate={rate}; pixel={(color == "white" ? 765 : 255)}\n";
        var runner = header + """
            import sys, pygame
            state = {}
            frames = []
            reads = []
            clocks = []
            flips = []
            cleanup = []
            original_quit = pygame.quit
            original_flip = pygame.display.flip
            def quit():
                cleanup.append(True)
                original_quit()
            def flip():
                flips.append(True)
                original_flip()
            def events():
                reads.append(True)
                return [pygame.event.Event(pygame.QUIT)] if len(reads) == 4 else []
            """ + $"\nnegative=pygame.K_{negativeCode}\npositive=pygame.K_{positiveCode}\n" + """
            def keys():
                selected = negative if len(frames) == 0 else positive
                return {negative: selected == negative, positive: selected == positive}
            class Clock:
                def __init__(self):
                    clocks.append(True)
                def tick(self, requested):
                    assert requested == rate
                    surface = state['screen']
                    assert surface.get_size() == (width, height)
                    assert sum(surface.get_at((state['xpos'], 20))[:3]) == pixel
                    assert sum(surface.get_at((0, 0))[:3]) == 0
                    frames.append(state['xpos'])
                    return 16
            pygame.event.get = events
            pygame.key.get_pressed = keys
            pygame.time.Clock = Clock
            pygame.display.flip = flip
            pygame.quit = quit
            exec(compile(sys.argv[1], '<generated>', 'exec'), state)
            assert frames == [initial-speed, initial, initial+speed], frames
            assert state['frame'] == 3
            assert len(reads) == 4 and len(clocks) == 1 and len(flips) == 3 and len(cleanup) == 1
            assert not pygame.get_init()
            """;
        await Execute(code, string.Empty, runner);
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
