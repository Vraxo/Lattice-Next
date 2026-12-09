using Lattice.Server;
using Xunit;

namespace Lattice.Server.Tests;

public sealed class OpenAiCompletionFormatterTests
{
    [Fact]
    public void Formats_distinct_tool_names_without_duplicates()
    {
        var calls = new[]
        {
            new OpenAiFunctionToolCall("call-1", "function", new OpenAiFunctionCall("echo", "{}")),
            new OpenAiFunctionToolCall("call-2", "function", new OpenAiFunctionCall("ECHO", "{}")),
            new OpenAiFunctionToolCall("call-3", "function", new OpenAiFunctionCall("sum", "{}"))
        };

        Assert.Equal(
            "Resolved the request to manifest function(s): echo, sum.",
            OpenAiCompletionFormatter.FormatToolCallTrace(calls));
    }

    [Fact]
    public void Formats_consumed_tool_names_without_duplicates()
    {
        Assert.Equal(
            "Consumed result(s) from manifest function(s): echo, sum.",
            OpenAiCompletionFormatter.FormatConsumedToolResultTrace(["echo", "ECHO", "sum"]));
    }

    [Fact]
    public void Empty_execution_has_empty_trace_and_null_response_is_explained()
    {
        Assert.Equal(string.Empty, OpenAiCompletionFormatter.FormatExecutionTrace(null));
        Assert.Equal("I couldn't process an empty conversation.", OpenAiCompletionFormatter.FormatResponse(null));
    }
}
