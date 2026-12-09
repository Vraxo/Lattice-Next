using System.Net.Http.Json;
using System.Text.Json;
using Lattice.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Xunit;

using Xunit;

namespace Lattice.Server.Tests;

public sealed class OpenAiChatCompletionApiTests : OpenAiChatCompletionTestBase
{
    [Fact]
    public async Task Models_endpoint_returns_the_lattice_model()
    {
        await using var app = CreateApp();
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        using var response = await http.GetAsync("/v1/models");
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("list", document.RootElement.GetProperty("object").GetString());
        Assert.Equal(
            "lattice-next",
            document.RootElement.GetProperty("data")[0].GetProperty("id").GetString());
    }
}
