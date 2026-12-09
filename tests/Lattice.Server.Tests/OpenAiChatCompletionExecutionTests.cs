using Lattice.Server;
using Xunit;

namespace Lattice.Server.Tests;

public sealed class OpenAiChatCompletionExecutionTests
{
    [Fact]
    public void Failed_execution_exposes_error_and_is_not_successful()
    {
        var execution = OpenAiChatCompletionExecution.Failed("invalid request");

        Assert.False(execution.IsSuccess);
        Assert.Equal("invalid request", execution.Error);
        Assert.Null(execution.LastTurn);
        Assert.Null(execution.AcceptanceCriteriaEvaluation);
    }

    [Fact]
    public void Execution_without_error_is_successful()
    {
        var execution = new OpenAiChatCompletionExecution(null, null, null, null, null);

        Assert.True(execution.IsSuccess);
    }
}
