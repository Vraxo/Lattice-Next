using System.Collections.Immutable;
using System.Text.Json;
using Lattice.Core.Intelligence;
using Lattice.Core.Language;

namespace Lattice.Translators.LmStudio;

/// <summary>
/// Translates one ordinary-language utterance by asking a configured LM Studio model for LCE 0.9
/// candidates and validating everything it returns.
/// </summary>
public sealed class LmStudioSemanticsTranslator : ISemanticsTranslator
{
    private readonly HttpClient httpClient;
    private readonly LmStudioConfiguration configuration;
    private readonly LmStudioRuntime runtime;
    private readonly LceParser parser;
    private readonly Action<string>? reportStatus;

    public LmStudioSemanticsTranslator(
        HttpClient httpClient,
        LmStudioConfiguration configuration,
        LmStudioRuntime runtime,
        LceParser? parser = null,
        Action<string>? reportStatus = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(runtime);

        this.httpClient = httpClient;
        this.configuration = configuration;
        this.runtime = runtime;
        this.parser = parser ?? new LceParser();
        this.reportStatus = reportStatus;
    }

    public async ValueTask<SemanticTranslationResponse> TranslateAsync(
        string sourceText,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(sourceText))
        {
            return new SemanticTranslationResponse(
                ImmutableArray<SemanticTranslationCandidate>.Empty,
                "Input is empty.")
            {
                Outcome = SemanticTranslationOutcome.Invalid
            };
        }

        if (string.IsNullOrWhiteSpace(configuration.ModelKey))
        {
            throw new InvalidOperationException("No LM Studio model is configured. Run :translator setup first.");
        }

        var modelIdentifier = await runtime.EnsureModelReadyAsync(
            configuration.ModelKey,
            configuration.ModelIdentifier,
            reportStatus,
            cancellationToken).ConfigureAwait(false);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(runtime.RequestTimeout);

        using var request = runtime.CreateChatRequest(
            new
            {
                model = modelIdentifier,
                input = sourceText,
                system_prompt = LmStudioSemanticsPrompt.SystemPrompt,
                temperature = 0.0,
                max_output_tokens = LmStudioSemanticsPrompt.MaximumOutputTokens,
                reasoning = configuration.Reasoning,
                store = false
            });

        using var response = await httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            timeout.Token).ConfigureAwait(false);
        var responseBody = await runtime.ReadChatResponseAsync(response, timeout.Token)
            .ConfigureAwait(false);

        using var completion = JsonDocument.Parse(responseBody);
        var content = LmStudioChatResponseReader.GetAssistantMessageContent(completion.RootElement);

        try
        {
            return LmStudioTranslationResponseParser.Parse(content, parser);
        }
        catch (JsonException exception)
        {
            return new SemanticTranslationResponse(
                ImmutableArray<SemanticTranslationCandidate>.Empty,
                $"The translator returned malformed structured output: {exception.Message}")
            {
                Outcome = SemanticTranslationOutcome.Invalid
            };
        }
    }
}
