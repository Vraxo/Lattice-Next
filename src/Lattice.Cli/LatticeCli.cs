using System.Reflection;
using Lattice.Client;
using Lattice.Client.Http;
using Lattice.Runtime;

namespace Lattice.Cli;

public static class LatticeCli
{
    private const int SuccessExitCode = 0;
    private const int ProcessingErrorExitCode = 2;
    private const int KnowledgePackErrorExitCode = 3;
    private const int UsageErrorExitCode = 64;
    private const int InputOutputErrorExitCode = 66;
    private const int CancelledExitCode = 130;


    public static async Task<int> RunAsync(
        string[] arguments,
        TextReader standardInput,
        TextWriter standardOutput,
        TextWriter standardError,
        bool standardInputIsRedirected,
        CancellationToken cancellationToken = default)
    {
        if (!CliOptions.TryParse(arguments, out var options, out var parseError))
        {
            standardError.WriteLine(parseError);
            standardError.WriteLine(CliUsage.GetUsage());
            return UsageErrorExitCode;
        }

        if (options!.ShowHelp)
        {
            standardOutput.WriteLine(CliUsage.GetUsage());
            return SuccessExitCode;
        }

        if (options.ShowVersion)
        {
            standardOutput.WriteLine(
                Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "unknown");
            return SuccessExitCode;
        }

        if (options.InputFile is null &&
            options.InputText is null &&
            !standardInputIsRedirected)
        {
            standardError.WriteLine("No input was provided.");
            standardError.WriteLine(CliUsage.GetUsage());
            return UsageErrorExitCode;
        }

        var loadedPacks = new List<LatticeKnowledgePackResult>();
        Guid? sessionId = null;

        try
        {
            var input = await ReadInputAsync(
                options,
                standardInput,
                cancellationToken);

            if (string.IsNullOrWhiteSpace(input))
            {
                standardError.WriteLine("Input is empty.");
                standardError.WriteLine(CliUsage.GetUsage());
                return UsageErrorExitCode;
            }

            using var httpClient = options.ServerUrl is null
                ? null
                : new HttpClient
                {
                    BaseAddress = new Uri(options.ServerUrl.TrimEnd('/') + "/")
                };
            ILatticeClient client = httpClient is null
                ? new LatticeRuntimeClient()
                : new HttpLatticeClient(
                    httpClient,
                    Environment.GetEnvironmentVariable("LATTICE_SERVER_API_KEY"));
            await using var session = await client.CreateSessionAsync(cancellationToken);
            sessionId = session.SessionId;

            foreach (var packPath in options.KnowledgePackPaths)
            {
                var json = await File.ReadAllTextAsync(packPath, cancellationToken);
                var loaded = await session.LoadKnowledgePackAsync(json, cancellationToken);

                if (!loaded.IsSuccess)
                {
                    CliOutputWriter.WriteOutput(
                        options,
                        standardOutput,
                        standardError,
                        false,
                        sessionId,
                        loadedPacks,
                        null,
                        loaded.Error ?? $"Knowledge pack '{packPath}' could not be loaded.");
                    return KnowledgePackErrorExitCode;
                }

                loadedPacks.Add(loaded);
            }

            var turn = await session.SubmitAsync(input, cancellationToken);
            var success = turn.IsSuccess && turn.Utterances.All(
                utterance => utterance.Kind is not (
                    LatticeUtteranceResultKind.StatementRejected or
                    LatticeUtteranceResultKind.UnsupportedQuestion));

            CliOutputWriter.WriteOutput(
                options,
                standardOutput,
                standardError,
                success,
                sessionId,
                loadedPacks,
                turn,
                turn.Error);

            return success ? SuccessExitCode : ProcessingErrorExitCode;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            standardError.WriteLine("Operation cancelled.");
            return CancelledExitCode;
        }
        catch (IOException exception)
        {
            CliOutputWriter.WriteOutput(
                options,
                standardOutput,
                standardError,
                false,
                sessionId,
                loadedPacks,
                null,
                exception.Message);
            return InputOutputErrorExitCode;
        }
        catch (UnauthorizedAccessException exception)
        {
            CliOutputWriter.WriteOutput(
                options,
                standardOutput,
                standardError,
                false,
                sessionId,
                loadedPacks,
                null,
                exception.Message);
            return InputOutputErrorExitCode;
        }
        catch (HttpRequestException exception)
        {
            CliOutputWriter.WriteOutput(
                options,
                standardOutput,
                standardError,
                false,
                sessionId,
                loadedPacks,
                null,
                exception.Message);
            return InputOutputErrorExitCode;
        }
    }

    private static async Task<string> ReadInputAsync(
        CliOptions options,
        TextReader standardInput,
        CancellationToken cancellationToken)
    {
        if (options.InputFile is not null)
        {
            return await File.ReadAllTextAsync(options.InputFile, cancellationToken);
        }

        if (options.InputText is not null)
        {
            return options.InputText;
        }

        return await standardInput.ReadToEndAsync(cancellationToken);
    }
}
