using Lattice.Server;
using Xunit;

namespace Lattice.Server.Tests;

public sealed class OpenAiFunctionToolCallTests
{
    [Fact]
    public void Stores_call_id_type_and_function()
    {
        var function = new OpenAiFunctionCall("echo", "{}");
        var call = new OpenAiFunctionToolCall("call-1", "function", function);

        Assert.Equal("call-1", call.Id);
        Assert.Equal("function", call.Type);
        Assert.Same(function, call.Function);
    }
}
