using System.Text;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Lattice.Tui;

internal sealed class TuiScreen : IDisposable
{
    private readonly IAnsiConsole console;
    private readonly string runtimeLabel;
    private readonly List<(bool IsUser, string Content)> messages = [];
    private readonly List<string> history = [];
    private string statusLabel = "Ready";
    private int scrollOffset;
    private bool hasDrawn;
    private bool disposed;
    private readonly bool alternateScreen;
    private readonly bool previousTreatControlCAsInput;

    public TuiScreen(string runtimeLabel)
    {
        this.runtimeLabel = runtimeLabel;

        console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.Detect,
            ColorSystem = ColorSystemSupport.Detect,
            Out = new AnsiConsoleOutput(Console.Out)
        });

        previousTreatControlCAsInput = Console.TreatControlCAsInput;
        Console.TreatControlCAsInput = true;
        alternateScreen = console.Profile.Capabilities.Ansi;

        if (alternateScreen)
        {
            Console.Out.Write("\u001b[?1049h\u001b[?25l");
            Console.Out.Flush();
        }
        else
        {
            TrySetCursorVisible(false);
        }
    }

    public void AddUser(string content)
    {
        AddMessage(true, content);
    }

    public void AddAssistant(string content)
    {
        if (!string.IsNullOrWhiteSpace(content))
        {
            AddMessage(false, content.TrimEnd());
        }
    }

    public void SetStatus(string status)
    {
        statusLabel = status;
        Draw("Message", string.Empty, 0);
    }

    public string? ReadTurn()
    {
        return ReadInput("Message", true);
    }

    public string? ReadPrompt()
    {
        var response = ReadInput("Response", false);

        if (response is null)
        {
            AddAssistant("Prompt cancelled.");
        }
        else
        {
            AddUser(response);
        }

        return response;
    }

    private string? ReadInput(string prompt, bool useHistory)
    {
        var buffer = new StringBuilder();
        var cursor = 0;
        var historyIndex = history.Count;
        var historyDraft = string.Empty;

        Draw(prompt, buffer.ToString(), cursor);

        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            var controlPressed = (key.Modifiers & ConsoleModifiers.Control) != 0;
            var shiftPressed = (key.Modifiers & ConsoleModifiers.Shift) != 0;

            if (controlPressed && key.Key == ConsoleKey.C)
            {
                return null;
            }

            if (key.Key == ConsoleKey.Escape)
            {
                return null;
            }

            if (key.Key == ConsoleKey.Enter)
            {
                if (shiftPressed)
                {
                    buffer.Insert(cursor, '\n');
                    cursor++;
                    Draw(prompt, buffer.ToString(), cursor);
                    continue;
                }

                var result = buffer.ToString();

                if (useHistory && !string.IsNullOrWhiteSpace(result) &&
                    (history.Count == 0 || !string.Equals(history[^1], result, StringComparison.Ordinal)))
                {
                    history.Add(result);
                }

                return result;
            }

            if (key.Key == ConsoleKey.PageUp)
            {
                scrollOffset = Math.Min(scrollOffset + 8, Math.Max(0, GetConversationLineCount() - 1));
                Draw(prompt, buffer.ToString(), cursor);
                continue;
            }

            if (key.Key == ConsoleKey.PageDown)
            {
                scrollOffset = Math.Max(0, scrollOffset - 8);
                Draw(prompt, buffer.ToString(), cursor);
                continue;
            }

            if (controlPressed && key.Key == ConsoleKey.A)
            {
                cursor = 0;
            }
            else if (controlPressed && key.Key == ConsoleKey.E)
            {
                cursor = buffer.Length;
            }
            else if (controlPressed && key.Key == ConsoleKey.U)
            {
                buffer.Clear();
                cursor = 0;
            }
            else
            {
                switch (key.Key)
                {
                    case ConsoleKey.LeftArrow:
                        cursor = Math.Max(0, cursor - 1);
                        break;

                    case ConsoleKey.RightArrow:
                        cursor = Math.Min(buffer.Length, cursor + 1);
                        break;

                    case ConsoleKey.Home:
                        var previousNewLine = cursor == 0
                            ? -1
                            : buffer.ToString().LastIndexOf('\n', cursor - 1);
                        cursor = previousNewLine + 1;
                        break;

                    case ConsoleKey.End:
                        var nextNewLine = buffer.ToString().IndexOf('\n', cursor);
                        cursor = nextNewLine < 0 ? buffer.Length : nextNewLine;
                        break;

                    case ConsoleKey.Backspace:
                        if (cursor > 0)
                        {
                            buffer.Remove(cursor - 1, 1);
                            cursor--;
                        }

                        break;

                    case ConsoleKey.Delete:
                        if (cursor < buffer.Length)
                        {
                            buffer.Remove(cursor, 1);
                        }

                        break;

                    case ConsoleKey.UpArrow:
                        if (useHistory && !buffer.ToString().Contains('\n') && history.Count > 0)
                        {
                            if (historyIndex == history.Count)
                            {
                                historyDraft = buffer.ToString();
                            }

                            historyIndex = Math.Max(0, historyIndex - 1);
                            buffer.Clear().Append(history[historyIndex]);
                            cursor = buffer.Length;
                        }

                        break;

                    case ConsoleKey.DownArrow:
                        if (useHistory && !buffer.ToString().Contains('\n') && historyIndex < history.Count)
                        {
                            historyIndex++;

                            buffer.Clear().Append(
                                historyIndex == history.Count
                                    ? historyDraft
                                    : history[historyIndex]);

                            cursor = buffer.Length;
                        }

                        break;

                    default:
                        if (key.KeyChar != '\0' && !char.IsControl(key.KeyChar))
                        {
                            buffer.Insert(cursor, key.KeyChar);
                            cursor++;
                        }

                        break;
                }
            }

            Draw(prompt, buffer.ToString(), cursor);
        }
    }

    private void AddMessage(bool isUser, string content)
    {
        messages.Add((isUser, content.Replace("\r\n", "\n", StringComparison.Ordinal)));
        scrollOffset = 0;
        Draw("Message", string.Empty, 0);
    }

    private int GetConversationLineCount()
    {
        return messages.Sum(message => message.Content.Split('\n').Length);
    }

    private void Draw(string prompt, string input, int cursor)
    {
        var visibleLineCount = Math.Max(3, console.Profile.Height - 10);
        var conversationLines = new List<IRenderable>();

        foreach (var message in messages)
        {
            var contentLines = message.Content.Split('\n');
            var maximumBubbleWidth = Math.Max(12, Math.Min(88, console.Profile.Width - 4));
            var contentWidth = contentLines.Length == 0
                ? 0
                : contentLines.Max(line => line.Length);
            var bubbleWidth = Math.Min(maximumBubbleWidth, Math.Max(24, contentWidth + 4));
            var bubble = new Panel(new Markup(Markup.Escape(message.Content)))
                .Header(message.IsUser ? "[bold green]you[/]" : "[bold cyan]Lattice[/]")
                .Border(BoxBorder.Rounded)
                .BorderColor(message.IsUser ? Color.Green : Color.DarkCyan)
                .Padding(1, 0)
                .Width(bubbleWidth)
                .Expand(false);

            conversationLines.Add(message.IsUser
                ? Align.Right(bubble)
                : Align.Left(bubble));
        }

        var end = Math.Max(0, conversationLines.Count - scrollOffset);
        var start = Math.Max(0, end - visibleLineCount);
        var visibleMessages = conversationLines.Skip(start).Take(end - start).ToArray();

        IRenderable conversationContent = visibleMessages.Length == 0
            ? new Align(
                new Markup("[dim]Your session is ready. Enter a statement, question, or :help to see commands.[/]"),
                HorizontalAlignment.Center,
                VerticalAlignment.Middle)
            : new Rows(visibleMessages);

        var inputLineCount = input.Split('\n')
            .Sum(line => Math.Max(1, (int)Math.Ceiling((double)Math.Max(1, line.Length) / Math.Max(1, console.Profile.Width - 8))));
        var maximumInputHeight = Math.Max(5, console.Profile.Height / 2);
        var inputHeight = Math.Clamp(5 + inputLineCount - 1, 5, maximumInputHeight);

        var root = new Layout("Root")
            .SplitRows(
                new Layout("Header").Size(3),
                new Layout("Body").Ratio(1),
                new Layout("Input").Size(inputHeight),
                new Layout("Footer").Size(1));

        root["Header"].Update(
            new Panel(new Markup($"[bold cyan]Lattice[/] [dim]· symbolic workspace[/] [grey] {Markup.Escape(runtimeLabel)}[/] [dim]· {Markup.Escape(statusLabel)}[/]"))
                .Border(BoxBorder.None)
                .Padding(0, 0));

        root["Body"].Update(conversationContent);

        var cursorInput = input.Insert(Math.Clamp(cursor, 0, input.Length), "▏");
        var inputContent = new Rows(
            new Markup($"[dim]{Markup.Escape(prompt)}[/]"),
            new Markup($"[bold green]›[/] {Markup.Escape(cursorInput)}"));

        root["Input"].Update(
            new Panel(inputContent)
                .Header("Input")
                .Border(BoxBorder.Rounded)
                .BorderColor(Color.Green)
                .Padding(1, 0)
                .Expand());

        root["Footer"].Update(
            new Markup("[dim]Enter send · Shift+Enter newline · ↑↓ history · PgUp/PgDn scroll · Ctrl+A/E start/end · Ctrl+C quit[/]"));

        if (console.Profile.Capabilities.Ansi && hasDrawn)
        {
            Console.Out.Write("\u001b[H");
        }
        else
        {
            console.Clear();
        }

        console.Write(root);

        if (console.Profile.Capabilities.Ansi)
        {
            Console.Out.Write("\u001b[J");
        }

        Console.Out.Flush();
        hasDrawn = true;
    }

    private static void TrySetCursorVisible(bool visible)
    {
        try
        {
            Console.CursorVisible = visible;
        }
        catch (IOException)
        {
        }
        catch (PlatformNotSupportedException)
        {
        }
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;

        Console.TreatControlCAsInput = previousTreatControlCAsInput;

        if (alternateScreen)
        {
            Console.Out.Write("\u001b[?25h\u001b[?1049l");
            Console.Out.Flush();
        }
        else
        {
            TrySetCursorVisible(true);
        }
    }
}
