using System.Net.Http.Json;
using System.Text.Json;
using Lattice.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Xunit;

using Xunit;

namespace Lattice.Server.Tests;

public sealed class OpenAiToolCallContinuationTests : OpenAiChatCompletionTestBase
{
    [Fact]
    public async Task Chat_completions_use_a_matching_tool_result_for_a_follow_up_tool_call()
    {
        using var toolDirectory = new TemporaryCalculatorToolDirectory();
        await using var app = CreateApp(toolDirectory.Path);
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        using var response = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new object[]
                {
                    new { role = "user", content = "What is 12 multiplied by 3?" },
                    new
                    {
                        role = "assistant",
                        content = (string?)null,
                        tool_calls = new[]
                        {
                            new
                            {
                                id = "call_calculator_1",
                                type = "function",
                                function = new { name = "calculator", arguments = """{"left":12,"operation":"multiply","right":3}""" }
                            }
                        }
                    },
                    new { role = "tool", tool_call_id = "call_calculator_1", name = "calculator", content = "36" },
                    new { role = "user", content = "Multiply that by 5." }
                },
                tools = new[]
                {
                    new
                    {
                        type = "function",
                        function = new
                        {
                            name = "calculator",
                            parameters = new
                            {
                                type = "object",
                                properties = new
                                {
                                    left = new { type = "number" },
                                    operation = new { type = "string" },
                                    right = new { type = "number" }
                                },
                                required = new[] { "left", "operation", "right" }
                            }
                        }
                    }
                }
            });
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var choice = document.RootElement.GetProperty("choices")[0];
        var toolCall = choice.GetProperty("message").GetProperty("tool_calls")[0];

        Assert.Equal("tool_calls", choice.GetProperty("finish_reason").GetString());
        Assert.Equal("calculator", toolCall.GetProperty("function").GetProperty("name").GetString());

        using var arguments = JsonDocument.Parse(
            toolCall.GetProperty("function").GetProperty("arguments").GetString()!);
        Assert.Equal(36m, arguments.RootElement.GetProperty("left").GetDecimal());
        Assert.Equal("multiply", arguments.RootElement.GetProperty("operation").GetString());
        Assert.Equal(5m, arguments.RootElement.GetProperty("right").GetDecimal());
    }

    [Fact]
    public async Task Chat_completions_finish_a_tool_call_after_the_client_returns_its_result()
    {
        using var toolDirectory = new TemporaryCalculatorToolDirectory();
        await using var app = CreateApp(toolDirectory.Path);
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        var advertisedTools = new[]
        {
            new
            {
                type = "function",
                function = new
                {
                    name = "calculator",
                    parameters = new
                    {
                        type = "object",
                        properties = new
                        {
                            left = new { type = "number" },
                            operation = new { type = "string" },
                            right = new { type = "number" }
                        },
                        required = new[] { "left", "operation", "right" }
                    }
                }
            }
        };

        using var firstResponse = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new[]
                {
                    new { role = "user", content = "What is 12 multiplied by 3?" }
                },
                tools = advertisedTools
            });
        firstResponse.EnsureSuccessStatusCode();

        using var firstDocument = JsonDocument.Parse(await firstResponse.Content.ReadAsStringAsync());
        var firstChoice = firstDocument.RootElement.GetProperty("choices")[0];
        Assert.Equal("tool_calls", firstChoice.GetProperty("finish_reason").GetString());

        var assistantMessage = firstChoice.GetProperty("message").Clone();
        var call = assistantMessage.GetProperty("tool_calls")[0];
        var callId = call.GetProperty("id").GetString();

        using var secondResponse = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new object[]
                {
                    new { role = "user", content = "What is 12 multiplied by 3?" },
                    assistantMessage,
                    new { role = "tool", tool_call_id = callId, name = "calculator", content = "36" }
                },
                tools = advertisedTools
            });
        secondResponse.EnsureSuccessStatusCode();

        using var secondDocument = JsonDocument.Parse(await secondResponse.Content.ReadAsStringAsync());
        var secondChoice = secondDocument.RootElement.GetProperty("choices")[0];
        var secondMessage = secondChoice.GetProperty("message");

        Assert.Equal("stop", secondChoice.GetProperty("finish_reason").GetString());
        Assert.Equal("12 multiplied by 3 is 36.", secondMessage.GetProperty("content").GetString());
        Assert.False(secondMessage.TryGetProperty("tool_calls", out _));
    }

    [Fact]
    public async Task Chat_completions_advance_a_declared_tool_chain_using_each_client_result()
    {
        using var toolDirectory = new TemporaryCalculatorToolDirectory();
        await using var app = CreateApp(toolDirectory.Path);
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        var advertisedTools = new[]
        {
            new
            {
                type = "function",
                function = new
                {
                    name = "calculator",
                    parameters = new
                    {
                        type = "object",
                        properties = new
                        {
                            left = new { type = "number" },
                            operation = new { type = "string" },
                            right = new { type = "number" }
                        },
                        required = new[] { "left", "operation", "right" }
                    }
                }
            }
        };

        using var firstResponse = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new[]
                {
                    new { role = "user", content = "What is 12 multiplied by 3 then multiply that by 5?" }
                },
                tools = advertisedTools
            });
        firstResponse.EnsureSuccessStatusCode();

        using var firstDocument = JsonDocument.Parse(await firstResponse.Content.ReadAsStringAsync());
        var firstMessage = firstDocument.RootElement.GetProperty("choices")[0].GetProperty("message");
        var firstCall = firstMessage.GetProperty("tool_calls")[0].Clone();
        var firstCallId = firstCall.GetProperty("id").GetString();

        using var secondResponse = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new object[]
                {
                    new { role = "user", content = "What is 12 multiplied by 3 then multiply that by 5?" },
                    new { role = "assistant", content = (string?)null, tool_calls = new[] { firstCall } },
                    new { role = "tool", tool_call_id = firstCallId, name = "calculator", content = "36" }
                },
                tools = advertisedTools
            });
        secondResponse.EnsureSuccessStatusCode();

        using var secondDocument = JsonDocument.Parse(await secondResponse.Content.ReadAsStringAsync());
        var secondChoice = secondDocument.RootElement.GetProperty("choices")[0];
        var secondMessage = secondChoice.GetProperty("message");
        Assert.Equal("tool_calls", secondChoice.GetProperty("finish_reason").GetString());

        using var secondArguments = JsonDocument.Parse(
            secondMessage.GetProperty("tool_calls")[0].GetProperty("function")
                .GetProperty("arguments").GetString()!);
        Assert.Equal(36m, secondArguments.RootElement.GetProperty("left").GetDecimal());
        Assert.Equal("multiply", secondArguments.RootElement.GetProperty("operation").GetString());
        Assert.Equal(5m, secondArguments.RootElement.GetProperty("right").GetDecimal());

        var secondCall = secondMessage.GetProperty("tool_calls")[0].Clone();
        var secondCallId = secondCall.GetProperty("id").GetString();

        using var thirdResponse = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new object[]
                {
                    new { role = "user", content = "What is 12 multiplied by 3 then multiply that by 5?" },
                    new { role = "assistant", content = (string?)null, tool_calls = new[] { firstCall } },
                    new { role = "tool", tool_call_id = firstCallId, name = "calculator", content = "36" },
                    new { role = "assistant", content = (string?)null, tool_calls = new[] { secondCall } },
                    new { role = "tool", tool_call_id = secondCallId, name = "calculator", content = "180" }
                },
                tools = advertisedTools
            });
        thirdResponse.EnsureSuccessStatusCode();

        using var thirdDocument = JsonDocument.Parse(await thirdResponse.Content.ReadAsStringAsync());
        var thirdChoice = thirdDocument.RootElement.GetProperty("choices")[0];
        var thirdMessage = thirdChoice.GetProperty("message");

        Assert.Equal("stop", thirdChoice.GetProperty("finish_reason").GetString());
        Assert.Equal("36 multiplied by 5 is 180.", thirdMessage.GetProperty("content").GetString());
        Assert.False(thirdMessage.TryGetProperty("tool_calls", out _));
    }

    [Fact]
    public async Task Chat_completions_complete_a_multi_tool_client_round_trip()
    {
        using var toolDirectory = new TemporaryCalculatorToolDirectory();
        await using var app = CreateApp(toolDirectory.Path);
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        var advertisedTools = new[]
        {
            new
            {
                type = "function",
                function = new
                {
                    name = "calculator",
                    parameters = new
                    {
                        type = "object",
                        properties = new
                        {
                            left = new { type = "number" },
                            operation = new { type = "string" },
                            right = new { type = "number" }
                        },
                        required = new[] { "left", "operation", "right" }
                    }
                }
            }
        };

        using var firstResponse = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new[]
                {
                    new { role = "user", content = "What is 12 multiplied by 3?; What is 4 multiplied by 5?" }
                },
                tools = advertisedTools
            });
        firstResponse.EnsureSuccessStatusCode();

        using var firstDocument = JsonDocument.Parse(await firstResponse.Content.ReadAsStringAsync());
        var firstChoice = firstDocument.RootElement.GetProperty("choices")[0];
        Assert.Equal("tool_calls", firstChoice.GetProperty("finish_reason").GetString());

        var assistantMessage = firstChoice.GetProperty("message").Clone();
        var calls = assistantMessage.GetProperty("tool_calls");
        Assert.Equal(2, calls.GetArrayLength());

        var toolResults = calls.EnumerateArray().Select(call =>
        {
            var function = call.GetProperty("function");
            using var arguments = JsonDocument.Parse(function.GetProperty("arguments").GetString()!);
            var left = arguments.RootElement.GetProperty("left").GetDecimal();
            var right = arguments.RootElement.GetProperty("right").GetDecimal();
            return new
            {
                role = "tool",
                tool_call_id = call.GetProperty("id").GetString(),
                name = function.GetProperty("name").GetString(),
                content = (left * right).ToString(System.Globalization.CultureInfo.InvariantCulture)
            };
        }).ToArray();

        Assert.Equal("36", toolResults[0].content);
        Assert.Equal("20", toolResults[1].content);

        var followUpMessages = new object[]
        {
            new { role = "user", content = "What is 12 multiplied by 3?; What is 4 multiplied by 5?" },
            assistantMessage,
            toolResults[0],
            toolResults[1],
            new { role = "user", content = "Multiply that by 5." }
        };

        using var followUpResponse = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = followUpMessages,
                tools = advertisedTools
            });
        followUpResponse.EnsureSuccessStatusCode();

        using var followUpDocument = JsonDocument.Parse(await followUpResponse.Content.ReadAsStringAsync());
        var followUpChoice = followUpDocument.RootElement.GetProperty("choices")[0];
        var followUpCall = followUpChoice.GetProperty("message").GetProperty("tool_calls")[0];

        Assert.Equal("tool_calls", followUpChoice.GetProperty("finish_reason").GetString());
        using var followUpArguments = JsonDocument.Parse(
            followUpCall.GetProperty("function").GetProperty("arguments").GetString()!);
        Assert.Equal(20m, followUpArguments.RootElement.GetProperty("left").GetDecimal());
        Assert.Equal(5m, followUpArguments.RootElement.GetProperty("right").GetDecimal());
    }
}
