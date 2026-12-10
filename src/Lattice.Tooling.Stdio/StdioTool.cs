using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Lattice.Core.Tools;

namespace Lattice.Tooling.Stdio;

public sealed class StdioTool : ITool
{
    private const int MaximumDiagnosticCharacters = 8192;

    private readonly string command;
    private readonly IReadOnlyList<string> arguments;
    private readonly string workingDirectory;

    public StdioTool(
        ToolDescriptor descriptor,
        string command,
        IReadOnlyList<string> arguments,
        string workingDirectory)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(arguments);

        Descriptor = descriptor;
        this.command = command;
        this.arguments = arguments;
        this.workingDirectory = workingDirectory;
    }

    public ToolDescriptor Descriptor { get; }

    public async ValueTask<ToolExecutionResult> ExecuteAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var requestId = Guid.NewGuid().ToString("N");
        var request = JsonSerializer.Serialize(new
        {
            protocolVersion = StdioProtocolResponseParser.ProtocolVersion,
            requestId,
            operation = "execute",
            arguments
        });

        var startInfo = new ProcessStartInfo
        {
            FileName = command,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        foreach (var argument in this.arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process
        {
            StartInfo = startInfo
        };

        try
        {
            if (!process.Start())
            {
                return ToolExecutionResult.Failure("The external tool process could not be started.");
            }

            var standardErrorTask = BoundedStdioReader.ReadBoundedToEndAsync(
                process.StandardError,
                MaximumDiagnosticCharacters);

            await process.StandardInput.WriteLineAsync(request);
            await process.StandardInput.FlushAsync(cancellationToken);
            process.StandardInput.Close();

            var responseLine = await BoundedStdioReader.ReadResponseLineAsync(process.StandardOutput, cancellationToken);

            if (responseLine is null)
            {
                await process.WaitForExitAsync(cancellationToken);
                var emptyOutputError = await standardErrorTask;

                return ToolExecutionResult.Failure(
                    CreateProcessFailure(process.ExitCode, emptyOutputError));
            }

            var trailingOutputTask = BoundedStdioReader.ReadBoundedToEndAsync(
                process.StandardOutput,
                MaximumDiagnosticCharacters);

            await process.WaitForExitAsync(cancellationToken);

            var standardError = await standardErrorTask;
            var trailingOutput = await trailingOutputTask;

            if (process.ExitCode != 0)
            {
                return ToolExecutionResult.Failure(
                    CreateProcessFailure(process.ExitCode, standardError));
            }

            if (!string.IsNullOrWhiteSpace(trailingOutput))
            {
                return ToolExecutionResult.Failure(
                    "The external tool wrote unexpected data after its response.");
            }

            return StdioProtocolResponseParser.ParseResponse(responseLine, requestId);
        }
        catch (InvalidDataException)
        {
            TryKill(process);
            return ToolExecutionResult.Failure("The external tool response exceeded the one-megabyte limit.");
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            throw;
        }
        catch (Exception exception) when (
            exception is IOException or
            UnauthorizedAccessException or
            Win32Exception or
            InvalidOperationException)
        {
            TryKill(process);
            return ToolExecutionResult.Failure("The external tool process failed during communication.");
        }
        finally
        {
            TryKill(process);
        }
    }

    private static string CreateProcessFailure(int exitCode, string standardError)
    {
        var diagnostic = standardError.Trim();

        if (diagnostic.Length > MaximumDiagnosticCharacters)
        {
            diagnostic = diagnostic[..MaximumDiagnosticCharacters];
        }

        return diagnostic.Length == 0
            ? $"The external tool exited with code {exitCode} without returning a response."
            : $"The external tool exited with code {exitCode}: {diagnostic}";
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
        }
        catch (Win32Exception)
        {
        }
    }
}
