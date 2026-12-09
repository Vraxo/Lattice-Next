using System.Text.Json;
using Lattice.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Lattice.Server.Tests;

public sealed class OpenAiErrorTests
{
    [Fact]
    public async Task BadRequest_returns_openai_error_envelope()
    {
        var context = new DefaultHttpContext();
        context.RequestServices = new ServiceCollection().AddLogging().AddOptions().BuildServiceProvider();
        await using var body = new MemoryStream();
        context.Response.Body = body;

        await OpenAiError.BadRequest("invalid input").ExecuteAsync(context);

        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
        body.Position = 0;
        using var document = await JsonDocument.ParseAsync(body);
        var error = document.RootElement.GetProperty("error");
        Assert.Equal("invalid input", error.GetProperty("message").GetString());
        Assert.Equal("invalid_request_error", error.GetProperty("type").GetString());
    }
}
