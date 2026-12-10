using System.Diagnostics;

namespace Lattice.Translators.LmStudio;

/// <summary>
/// Owns the LM Studio server process contract: detect that the server is down, start it through the
/// CLI, and wait until it answers. It does not build chat requests or parse model catalogs.
/// </summary>
internal sealed class LmStudioServerLifecycle
{
    private readonly LmStudioConfiguration configuration;
    private readonly ILmStudioProcessRunner processRunner;
    private readonly Uri serverBaseAddress;
    private readonly LmStudioHttpTransport transport;

    public LmStudioServerLifecycle(
        LmStudioConfiguration configuration,
        ILmStudioProcessRunner processRunner,
        Uri serverBaseAddress,
        LmStudioHttpTransport transport)
    {
        this.configuration = configuration;
        this.processRunner = processRunner;
        this.serverBaseAddress = serverBaseAddress;
        this.transport = transport;
    }

    internal Task<LmStudioProcessResult> LoadModelAsync(
        string modelKey,
        string requestedIdentifier,
        CancellationToken cancellationToken) =>
        processRunner.RunAsync(
            configuration.LmsExecutable,
            new[] { "load", modelKey, "--identifier", requestedIdentifier },
            TimeSpan.FromSeconds(configuration.ModelLoadTimeoutSeconds),
            cancellationToken);

    internal async Task EnsureServerReadyAsync(
        Action<string>? reportStatus,
        CancellationToken cancellationToken)
    {
        try
        {
            using var models = await transport.GetJsonAsync("v1/models", TimeSpan.FromSeconds(5), cancellationToken)
                .ConfigureAwait(false);
            return;
        }
        catch (HttpRequestException exception) when (LmStudioHttpTransport.IsServerUnavailable(exception))
        {
        }

        reportStatus?.Invoke("LM Studio server is not responding. Starting it...");

        if (!processRunner.TryStartDetached(
            configuration.LmsExecutable,
            new[]
            {
                "server",
                "start",
                "--port",
                serverBaseAddress.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "--bind",
                "127.0.0.1"
            },
            out var startError))
        {
            throw new InvalidOperationException(
                startError ?? $"Could not start LM Studio using '{configuration.LmsExecutable}'.");
        }

        reportStatus?.Invoke("Waiting for the LM Studio server...");

        var startedAt = Stopwatch.GetTimestamp();
        var timeout = TimeSpan.FromSeconds(configuration.ServerStartupTimeoutSeconds);

        while (Stopwatch.GetElapsedTime(startedAt) < timeout)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                using var models = await transport.GetJsonAsync(
                    "v1/models",
                    TimeSpan.FromSeconds(5),
                    cancellationToken).ConfigureAwait(false);
                reportStatus?.Invoke("LM Studio server is ready.");
                return;
            }
            catch (HttpRequestException exception) when (LmStudioHttpTransport.IsServerUnavailable(exception))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken)
                    .ConfigureAwait(false);
            }
        }

        throw new TimeoutException(
            $"LM Studio did not become reachable at {serverBaseAddress} within {configuration.ServerStartupTimeoutSeconds} seconds. Check that LM Studio and its CLI are installed and that the configured port is available.");
    }
}
