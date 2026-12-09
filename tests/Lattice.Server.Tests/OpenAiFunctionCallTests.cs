using Lattice.Server;
using Xunit;

namespace Lattice.Server.Tests;

public sealed class OpenAiFunctionCallTests
{
    [Fact]
    public void Stores_function_name_and_arguments()
    {
        var call = new OpenAiFunctionCall("echo", """{"message":"hello"}""");

        Assert.Equal("echo", call.Name);
        Assert.Equal("""{"message":"hello"}""", call.Arguments);
    }
}
