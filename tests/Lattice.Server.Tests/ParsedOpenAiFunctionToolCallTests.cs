using Lattice.Server;
using Xunit;

namespace Lattice.Server.Tests;

public sealed class ParsedOpenAiFunctionToolCallTests
{
    [Fact]
    public void Stores_validated_function_call_fields()
    {
        var call = new ParsedOpenAiFunctionToolCall("call-1", "echo", """{"message":"hello"}""");

        Assert.Equal("call-1", call.Id);
        Assert.Equal("echo", call.FunctionName);
        Assert.Equal("""{"message":"hello"}""", call.ArgumentsJson);
    }
}
