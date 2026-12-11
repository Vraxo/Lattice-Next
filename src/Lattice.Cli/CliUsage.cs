namespace Lattice.Cli;

internal static class CliUsage
{
    internal static string GetUsage() =>
        """
        Lattice.Cli — non-interactive Lattice client

        Usage:
          lattice [options] <input>
          lattice [options] --input-file <path>
          command | lattice [options]

        Options:
          --load-pack <path>   Load a version 1 knowledge pack (repeatable).
          --input-file <path>  Read the turn from a file.
          --server <url>       Use a Lattice HTTP server instead of the local runtime.
          --format <format>    Output format: json (default) or text.
          --help, -h           Show this help.
          --version            Show the assembly version.
          --                   Treat remaining arguments as input text.

        Set LATTICE_SERVER_API_KEY when the server requires bearer-token authentication.

        Exit codes:
          0    Turn completed; every utterance was handled.
          2    Input was rejected or an utterance needs clarification.
          3    A knowledge pack failed validation.
          64   Invalid command-line usage.
          66   An input, knowledge-pack file, or server request failed.
          130  Operation cancelled.
        """;
}
