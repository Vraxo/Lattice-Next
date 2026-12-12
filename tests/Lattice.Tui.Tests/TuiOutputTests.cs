using Lattice.Runtime;
using Spectre.Console;
using Xunit;

namespace Lattice.Tui.Tests;

public sealed class TuiOutputTests
{
    [Fact]
    public async Task Responses_do_not_repeat_the_screen_speaker_label()
    {
        await using var session = await new LatticeRuntimeClient().CreateSessionAsync();
        using var output = new StringWriter();
        var previousConsole = AnsiConsole.Console;
        AnsiConsole.Console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.NoColors,
            Interactive = InteractionSupport.No,
            Out = new AnsiConsoleOutput(output)
        });

        try
        {
            var processor = new TuiUtteranceProcessor(session);
            await processor.ProcessAsync("Hi.");
            Assert.Equal("Hey.", output.ToString().Trim());

            output.GetStringBuilder().Clear();
            await processor.ProcessAsync("Fido is a dog. Is Fido a dog?");
            Assert.Contains("Stored", output.ToString());
            Assert.Contains("Yes.", output.ToString());
            Assert.DoesNotContain("Lattice ›", output.ToString());

            output.GetStringBuilder().Clear();
            Assert.True(await TuiKnowledgePackCommand.TryHandleAsync(":load ", session));
            Assert.Contains("Usage: :load", output.ToString());
            Assert.DoesNotContain("Lattice ›", output.ToString());
        }
        finally
        {
            AnsiConsole.Console = previousConsole;
        }
    }
}
