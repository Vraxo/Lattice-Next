namespace Lattice.Server;

/// <summary>
/// Exposes the supported OpenAI Chat Completions API surface over the Lattice runtime.
/// </summary>
internal static class OpenAiChatCompletionApi
{
    internal const string DefaultModel = "lattice-next";

    public static void MapEndpoints(WebApplication app)
    {
        app.MapGet("/v1/models", () => Results.Ok(new
        {
            @object = "list",
            data = new[]
            {
                new
                {
                    id = DefaultModel,
                    @object = "model",
                    created = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                    owned_by = "vraxo"
                }
            }
        }));

        app.MapPost("/v1/chat/completions", OpenAiChatCompletionHandler.CompleteAsync);
    }
}
