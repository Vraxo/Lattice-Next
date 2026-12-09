using Lattice.Core.Intelligence;
using Lattice.Server;
using Xunit;

namespace Lattice.Server.Tests;

public sealed class PendingOpenAiToolIntentTests
{
    [Fact]
    public void Stores_clause_index_intent_and_function_name()
    {
        var intent = new ToolIntent("echo", "{}", _ => "done");
        var pending = new PendingOpenAiToolIntent(2, intent, "echo");

        Assert.Equal(2, pending.ClauseIndex);
        Assert.Same(intent, pending.Intent);
        Assert.Equal("echo", pending.FunctionName);
    }
}
