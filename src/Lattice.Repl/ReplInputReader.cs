using System.Text;

namespace Lattice.Repl;

internal static class ReplInputReader
{
    private const int PasteBurstWindowMilliseconds = 20;
    private const int PastePollIntervalMilliseconds = 2;

    public static string? ReadTurn()
    {
        if (Console.IsInputRedirected)
        {
            return Console.ReadLine();
        }

        var buffer = new StringBuilder();
        var currentLineLength = 0;

        while (true)
        {
            var keyInfo = Console.ReadKey(intercept: true);

            // Ctrl+D on an empty buffer signals EOF, matching Console.ReadLine().
            if (keyInfo.Key == ConsoleKey.D &&
                (keyInfo.Modifiers & ConsoleModifiers.Control) != 0 &&
                buffer.Length == 0)
            {
                Console.WriteLine();
                return null;
            }

            if (keyInfo.Key == ConsoleKey.Enter || keyInfo.KeyChar is '\r' or '\n')
            {
                var explicitNewline = (keyInfo.Modifiers & (ConsoleModifiers.Shift | ConsoleModifiers.Alt)) != 0;
                if (explicitNewline || HasQueuedPasteInput())
                {
                    // Avoid double newlines when a paste delivers CR followed by LF.
                    if (keyInfo.KeyChar == '\n' && buffer.Length > 0 && buffer[^1] == '\n')
                    {
                        continue;
                    }

                    buffer.Append('\n');
                    currentLineLength = 0;
                    Console.WriteLine();
                    continue;
                }

                Console.WriteLine();
                return buffer.ToString();
            }

            if (keyInfo.Key == ConsoleKey.Backspace)
            {
                if (currentLineLength > 0 && buffer.Length > 0)
                {
                    buffer.Length--;
                    currentLineLength--;
                    Console.Write("\b \b");
                }

                continue;
            }

            // Ignore non-printable control characters except Tab.
            if (keyInfo.KeyChar == '\0' || (char.IsControl(keyInfo.KeyChar) && keyInfo.KeyChar != '\t'))
            {
                continue;
            }

            buffer.Append(keyInfo.KeyChar);
            currentLineLength++;
            Console.Write(keyInfo.KeyChar);
        }
    }

    private static bool HasQueuedPasteInput()
    {
        if (Console.KeyAvailable)
        {
            return true;
        }

        var waited = 0;
        while (waited < PasteBurstWindowMilliseconds)
        {
            Thread.Sleep(PastePollIntervalMilliseconds);
            waited += PastePollIntervalMilliseconds;
            if (Console.KeyAvailable)
            {
                return true;
            }
        }

        return false;
    }
}
