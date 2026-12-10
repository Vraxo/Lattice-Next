using System.Collections.Immutable;
using System.Diagnostics;
using System.Net.Http;

namespace Lattice.Translators.LmStudio;

/// <summary>
/// Public LM Studio facade: it serializes operations through one gate and decides when the server and
/// model must be ready. Starting the server, loading a model, and speaking HTTP are delegated to
/// <see cref="LmStudioServerLifecycle"/> and <see cref="LmStudioHttpTransport"/>.
/// </summary>
public sealed class LmStudioRuntime
{
    private readonly LmStudioConfiguration configuration;
    private readonly Uri serverBaseAddress;
    private readonly LmStudioHttpTransport transport;
    private readonly LmStudioServerLifecycle lifecycle;
    private readonly SemaphoreSlim operationGate = new(1, 1);

    public LmStudioRuntime(
        HttpClient httpClient,
        LmStudioConfiguration configuration,
        ILmStudioProcessRunner? processRunner = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(configuration);

        if (!configuration.TryValidate(out var error))
        {
            throw new ArgumentException(error, nameof(configuration));
        }

        this.configuration = configuration;
        serverBaseAddress = configuration.GetServerBaseAddress();
        transport = new LmStudioHttpTransport(httpClient, configuration, serverBaseAddress);
        lifecycle = new LmStudioServerLifecycle(
            configuration,
            processRunner ?? new LmStudioProcessRunner(),
            serverBaseAddress,
            transport);
    }

    public async Task<ImmutableArray<LmStudioInstalledModel>> ListInstalledModelsAsync(
        Action<string>? reportStatus = null,
        CancellationToken cancellationToken = default)
    {
        await operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await lifecycle.EnsureServerReadyAsync(reportStatus, cancellationToken)
                .ConfigureAwait(false);
            return await transport.GetInstalledModelsAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            operationGate.Release();
        }
    }

    public async Task<string> EnsureModelReadyAsync(
        string modelKey,
        string? preferredIdentifier = null,
        Action<string>? reportStatus = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(modelKey))
        {
            throw new ArgumentException("An LM Studio model key is required.", nameof(modelKey));
        }

        await operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await lifecycle.EnsureServerReadyAsync(reportStatus, cancellationToken)
                .ConfigureAwait(false);

            var loadedIdentifiers = await transport.GetLoadedModelIdentifiersAsync(cancellationToken)
                .ConfigureAwait(false);
            var requestedIdentifier = string.IsNullOrWhiteSpace(preferredIdentifier)
                ? modelKey
                : preferredIdentifier;

            var loadedIdentifier = LmStudioHttpTransport.FindIdentifier(
                loadedIdentifiers,
                requestedIdentifier,
                modelKey);

            if (loadedIdentifier is not null)
            {
                reportStatus?.Invoke($"LM Studio model '{loadedIdentifier}' is ready.");
                return loadedIdentifier;
            }

            var installedModels = await transport.GetInstalledModelsAsync(cancellationToken)
                .ConfigureAwait(false);
            var installedModel = installedModels.FirstOrDefault(model =>
                string.Equals(model.Key, modelKey, StringComparison.OrdinalIgnoreCase));

            if (installedModel is null)
            {
                throw new InvalidOperationException(
                    $"Model '{modelKey}' is not installed in LM Studio. Download or import it first, then run :translator setup.");
            }

            if (!installedModel.LoadedInstanceIds.IsDefaultOrEmpty)
            {
                var existingIdentifier = installedModel.LoadedInstanceIds[0];
                reportStatus?.Invoke($"LM Studio model '{installedModel.DisplayName}' is already loaded.");
                return existingIdentifier;
            }

            reportStatus?.Invoke($"Loading '{installedModel.DisplayName}' through the LM Studio CLI...");

            var loadResult = await lifecycle.LoadModelAsync(
                modelKey,
                requestedIdentifier,
                cancellationToken).ConfigureAwait(false);

            if (loadResult.ExitCode != 0)
            {
                var detail = string.IsNullOrWhiteSpace(loadResult.StandardError)
                    ? loadResult.StandardOutput
                    : loadResult.StandardError;
                throw new InvalidOperationException(
                    $"LM Studio could not load '{modelKey}' (exit code {loadResult.ExitCode}). {detail.Trim()}");
            }

            var startedAt = Stopwatch.GetTimestamp();
            var timeout = TimeSpan.FromSeconds(configuration.ModelLoadTimeoutSeconds);

            while (Stopwatch.GetElapsedTime(startedAt) < timeout)
            {
                cancellationToken.ThrowIfCancellationRequested();

                loadedIdentifiers = await transport.GetLoadedModelIdentifiersAsync(cancellationToken)
                    .ConfigureAwait(false);
                loadedIdentifier = LmStudioHttpTransport.FindIdentifier(
                    loadedIdentifiers,
                    requestedIdentifier,
                    modelKey);

                if (loadedIdentifier is not null)
                {
                    reportStatus?.Invoke($"LM Studio model '{loadedIdentifier}' is ready.");
                    return loadedIdentifier;
                }

                await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken)
                    .ConfigureAwait(false);
            }

            throw new TimeoutException(
                $"LM Studio reported that '{modelKey}' loaded, but it did not appear in /v1/models within {configuration.ModelLoadTimeoutSeconds} seconds.");
        }
        finally
        {
            operationGate.Release();
        }
    }

    public HttpRequestMessage CreateChatRequest(object body)
    {
        ArgumentNullException.ThrowIfNull(body);
        return transport.CreateRequest(
            HttpMethod.Post,
            "api/v1/chat",
            body);
    }

    public TimeSpan RequestTimeout => TimeSpan.FromSeconds(configuration.RequestTimeoutSeconds);

    public Task<string> ReadChatResponseAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken) =>
        transport.ReadChatResponseAsync(response, cancellationToken);
}
