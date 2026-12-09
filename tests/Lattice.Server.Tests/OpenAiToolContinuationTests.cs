using Lattice.Server;
using Xunit;

namespace Lattice.Server.Tests;

public sealed class OpenAiToolContinuationTests
{
    [Fact]
    public void Stores_next_calls_content_and_consumed_functions()
    {
        var calls = new[] { new OpenAiFunctionToolCall("call-1", "function", new OpenAiFunctionCall("echo", "{}")) };
        var continuation = new OpenAiToolContinuation(calls, null, ["echo"]);

        Assert.Same(calls, continuation.ToolCalls);
        Assert.Null(continuation.Content);
        Assert.Equal(["echo"], continuation.ConsumedFunctionNames);
    }
}
