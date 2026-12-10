using Spectre.Console;

namespace Lattice.Repl;

/// <summary>
/// Shared command-line parsing and error printing for the candidate evidence review commands.
/// </summary>
internal static class ReplCommandSupport
{
    internal static bool IsCommand(string input, string commandName) =>
        input.Equals(commandName, StringComparison.OrdinalIgnoreCase) ||
        input.StartsWith(commandName + " ", StringComparison.OrdinalIgnoreCase);

    internal static string GetArguments(string input, string commandName) =>
        input.Length > commandName.Length
            ? input[commandName.Length..].Trim()
            : string.Empty;

    internal static void WriteError(string message)
    {
        AnsiConsole.Markup("[bold red]Lattice[/] [dim]›[/] ");
        AnsiConsole.WriteLine(message);
        AnsiConsole.WriteLine();
    }
}
