using System.Collections.Immutable;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Lattice.Translators.LmStudio;

/// <summary>
/// Speaks HTTP to the LM Studio server: builds and sends requests, maps failures to exceptions, and
/// parses the catalog and loaded-model JSON shapes. It knows nothing about starting the server or
/// loading a model.
/// </summary>
internal sealed class LmStudioHttpTransport
{
    private readonly HttpClient httpClient;
    private readonly LmStudioConfiguration configuration;
    private readonly Uri serverBaseAddress;

    public LmStudioHttpTransport(
        HttpClient httpClient,
        LmStudioConfiguration configuration,
        Uri serverBaseAddress)
    {
        this.httpClient = httpClient;
        this.configuration = configuration;
        this.serverBaseAddress = serverBaseAddress;
    }

    internal async Task<ImmutableArray<LmStudioInstalledModel>> GetInstalledModelsAsync(
        CancellationToken cancellationToken)
    {
        using var document = await GetJsonAsync(
            "api/v1/models",
            TimeSpan.FromSeconds(15),
            cancellationToken).ConfigureAwait(false);
        var root = document.RootElement;

        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("models", out var models) ||
            models.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("LM Studio returned an invalid installed-model catalog.");
        }

        var result = ImmutableArray.CreateBuilder<LmStudioInstalledModel>();

        foreach (var model in models.EnumerateArray())
        {
            if (!string.Equals(GetString(model, "type"), "llm", StringComparison.Ordinal))
            {
                continue;
            }

            var key = GetString(model, "key");

            if (string.IsNullOrWhiteSpace(key))
            {
                continue;
            }

            var loadedInstanceIds = ImmutableArray.CreateBuilder<string>();

            if (model.TryGetProperty("loaded_instances", out var instances) &&
                instances.ValueKind == JsonValueKind.Array)
            {
                foreach (var instance in instances.EnumerateArray())
                {
                    var identifier = instance.ValueKind == JsonValueKind.String
                        ? instance.GetString()
                        : GetString(instance, "id");

                    if (!string.IsNullOrWhiteSpace(identifier))
                    {
                        loadedInstanceIds.Add(identifier);
                    }
                }
            }

            var sizeBytes = model.TryGetProperty("size_bytes", out var size) &&
                size.TryGetInt64(out var parsedSize)
                    ? parsedSize
                    : 0;

            result.Add(new LmStudioInstalledModel(
                key,
                GetString(model, "display_name") ?? key,
                GetString(model, "params_string"),
                sizeBytes,
                loadedInstanceIds.ToImmutable()));
        }

        return result.ToImmutable();
    }

    internal async Task<ImmutableArray<string>> GetLoadedModelIdentifiersAsync(
        CancellationToken cancellationToken)
    {
        using var document = await GetJsonAsync(
            "v1/models",
            TimeSpan.FromSeconds(10),
            cancellationToken).ConfigureAwait(false);
        var root = document.RootElement;

        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("data", out var models) ||
            models.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("LM Studio returned an invalid loaded-model list.");
        }

        return models.EnumerateArray()
            .Select(model => GetString(model, "id"))
            .Where(identifier => !string.IsNullOrWhiteSpace(identifier))
            .Select(identifier => identifier!)
            .ToImmutableArray();
    }

    internal async Task<JsonDocument> GetJsonAsync(
        string relativePath,
        TimeSpan requestTimeout,
        CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Get, relativePath);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(requestTimeout);

        using var response = await httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            timeout.Token).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(timeout.Token)
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"LM Studio returned HTTP {(int)response.StatusCode}: {TrimDetail(body)}",
                null,
                response.StatusCode);
        }

        return JsonDocument.Parse(body);
    }

    internal async Task<string> ReadChatResponseAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken)
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"LM Studio returned HTTP {(int)response.StatusCode}: {TrimDetail(body)}",
                null,
                response.StatusCode);
        }

        return body;
    }

    internal HttpRequestMessage CreateRequest(
        HttpMethod method,
        string relativePath,
        object? body = null)
    {
        var request = new HttpRequestMessage(
            method,
            new Uri(serverBaseAddress, relativePath));

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (!string.IsNullOrWhiteSpace(configuration.ApiToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue(
                "Bearer",
                configuration.ApiToken);
        }

        return request;
    }

    internal static bool IsServerUnavailable(HttpRequestException exception) =>
        exception.StatusCode is null or
            HttpStatusCode.BadGateway or
            HttpStatusCode.ServiceUnavailable or
            HttpStatusCode.GatewayTimeout;

    private static string TrimDetail(string detail) =>
        detail.Length > 500 ? detail[..500] : detail;

    private static string? GetString(JsonElement element, string propertyName) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(propertyName, out var value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    internal static string? FindIdentifier(
        ImmutableArray<string> identifiers,
        string preferredIdentifier,
        string modelKey)
    {
        var preferred = identifiers.FirstOrDefault(identifier =>
            string.Equals(identifier, preferredIdentifier, StringComparison.OrdinalIgnoreCase));

        return preferred ?? identifiers.FirstOrDefault(identifier =>
            string.Equals(identifier, modelKey, StringComparison.OrdinalIgnoreCase));
    }
}
