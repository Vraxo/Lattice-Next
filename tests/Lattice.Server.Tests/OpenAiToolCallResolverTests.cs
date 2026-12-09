using System.Net.Http.Json;
using System.Text.Json;
using Lattice.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Xunit;

using Xunit;

namespace Lattice.Server.Tests;

public sealed class OpenAiToolCallResolverTests : OpenAiChatCompletionTestBase
{
    [Fact]
    public async Task Chat_completions_offer_the_client_generated_program_save_function_for_supported_code_requests()
    {
        using var toolDirectory = new TemporaryClientGeneratedProgramToolDirectory();
        await using var app = CreateApp(toolDirectory.Path);
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        using var response = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new[] { new { role = "user", content = "Write Pong in Python." } },
                tools = new[]
                {
                    new
                    {
                        type = "function",
                        function = new
                        {
                            name = "lattice_save_generated_program",
                            parameters = new
                            {
                                type = "object",
                                properties = new
                                {
                                    subject = new { type = "string" },
                                    language = new { type = "string" }
                                },
                                required = new[] { "subject", "language" }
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
        Assert.Equal(
            "lattice_save_generated_program",
            toolCall.GetProperty("function").GetProperty("name").GetString());

        using var arguments = JsonDocument.Parse(
            toolCall.GetProperty("function").GetProperty("arguments").GetString()!);
        Assert.Equal("Pong", arguments.RootElement.GetProperty("subject").GetString());
        Assert.Equal("python", arguments.RootElement.GetProperty("language").GetString());

        using var followUpResponse = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new object[]
                {
                    new { role = "user", content = "Write Pong in Python." },
                    choice.GetProperty("message").Clone(),
                    new
                    {
                        role = "tool",
                        tool_call_id = toolCall.GetProperty("id").GetString(),
                        name = "lattice_save_generated_program",
                        content = "Saved pong.py"
                    }
                },
                tools = new[]
                {
                    new
                    {
                        type = "function",
                        function = new
                        {
                            name = "lattice_save_generated_program",
                            parameters = new
                            {
                                type = "object",
                                properties = new
                                {
                                    subject = new { type = "string" },
                                    language = new { type = "string" }
                                },
                                required = new[] { "subject", "language" }
                            }
                        }
                    }
                }
            });
        followUpResponse.EnsureSuccessStatusCode();

        using var followUpDocument = JsonDocument.Parse(
            await followUpResponse.Content.ReadAsStringAsync());
        var followUpChoice = followUpDocument.RootElement.GetProperty("choices")[0];

        Assert.Equal("stop", followUpChoice.GetProperty("finish_reason").GetString());
        Assert.Equal(
            "The client reported: Saved pong.py.",
            followUpChoice.GetProperty("message").GetProperty("content").GetString());
        Assert.False(
            followUpChoice.GetProperty("message").TryGetProperty("tool_calls", out _));
    }

    [Fact]
    public async Task Client_generated_program_function_does_not_intercept_unsupported_languages_or_ordinary_writing()
    {
        using var toolDirectory = new TemporaryClientGeneratedProgramToolDirectory();
        await using var app = CreateApp(toolDirectory.Path);
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        using var response = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new[] { new { role = "user", content = "Write a poem in English." } },
                tools = new[]
                {
                    new
                    {
                        type = "function",
                        function = new
                        {
                            name = "lattice_save_generated_program",
                            parameters = new
                            {
                                type = "object",
                                properties = new
                                {
                                    subject = new { type = "string" },
                                    language = new { type = "string" }
                                },
                                required = new[] { "subject", "language" }
                            }
                        }
                    }
                }
            });
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var choice = document.RootElement.GetProperty("choices")[0];

        Assert.Equal("stop", choice.GetProperty("finish_reason").GetString());
        Assert.False(choice.GetProperty("message").TryGetProperty("tool_calls", out _));

        using var javascriptResponse = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new[] { new { role = "user", content = "Write Pong in JavaScript." } },
                tools = new[]
                {
                    new
                    {
                        type = "function",
                        function = new
                        {
                            name = "lattice_save_generated_program",
                            parameters = new
                            {
                                type = "object",
                                properties = new
                                {
                                    subject = new { type = "string" },
                                    language = new { type = "string" }
                                },
                                required = new[] { "subject", "language" }
                            }
                        }
                    }
                }
            });
        javascriptResponse.EnsureSuccessStatusCode();

        using var javascriptDocument = JsonDocument.Parse(
            await javascriptResponse.Content.ReadAsStringAsync());
        var javascriptChoice = javascriptDocument.RootElement.GetProperty("choices")[0];

        Assert.Equal("stop", javascriptChoice.GetProperty("finish_reason").GetString());
        Assert.False(javascriptChoice.GetProperty("message").TryGetProperty("tool_calls", out _));
    }

    [Fact]
    public async Task Client_run_generated_program_function_advertises_javascript_for_a_supported_generation_request()
    {
        using var toolDirectory = new TemporaryClientRunGeneratedProgramToolDirectory();
        await using var app = CreateApp(toolDirectory.Path);
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        using var response = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new[] { new { role = "user", content = "Run a Hello World program in JavaScript." } },
                tools = new[]
                {
                    new
                    {
                        type = "function",
                        function = new
                        {
                            name = "lattice_run_generated_program",
                            parameters = new
                            {
                                type = "object",
                                properties = new
                                {
                                    subject = new { type = "string" },
                                    language = new { type = "string" },
                                    expectedOutput = new { type = "string" },

                                },
                                required = new[] { "subject", "language" }
                            }
                        }
                    }
                }
            });
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var choice = document.RootElement.GetProperty("choices")[0];
        Assert.Equal("tool_calls", choice.GetProperty("finish_reason").GetString());
        var toolCall = Assert.Single(choice.GetProperty("message").GetProperty("tool_calls").EnumerateArray());
        Assert.Equal(
            "lattice_run_generated_program",
            toolCall.GetProperty("function").GetProperty("name").GetString());
        using var arguments = JsonDocument.Parse(
            toolCall.GetProperty("function").GetProperty("arguments").GetString()!);
        Assert.Equal("javascript", arguments.RootElement.GetProperty("language").GetString());
        Assert.Contains(
            "Hello World",
            arguments.RootElement.GetProperty("subject").GetString()!,
            StringComparison.OrdinalIgnoreCase);

        using var unsupportedResponse = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new[] { new { role = "user", content = "Run a Hello World program in Ruby." } },
                tools = new[]
                {
                    new
                    {
                        type = "function",
                        function = new
                        {
                            name = "lattice_run_generated_program",
                            parameters = new
                            {
                                type = "object",
                                properties = new
                                {
                                    subject = new { type = "string" },
                                    language = new { type = "string" },
                                    expectedOutput = new { type = "string" },

                                },
                                required = new[] { "subject", "language" }
                            }
                        }
                    }
                }
            });
        unsupportedResponse.EnsureSuccessStatusCode();
        using var unsupportedDocument = JsonDocument.Parse(await unsupportedResponse.Content.ReadAsStringAsync());
        var unsupportedChoice = unsupportedDocument.RootElement.GetProperty("choices")[0];
        Assert.Equal("stop", unsupportedChoice.GetProperty("finish_reason").GetString());
        Assert.False(unsupportedChoice.GetProperty("message").TryGetProperty("tool_calls", out _));
    }

    [Fact]
    public async Task Chat_completions_preserve_explicit_stdout_acceptance_text_for_client_run_generated_program_function()
    {
        using var toolDirectory = new TemporaryClientRunGeneratedProgramToolDirectory();
        await using var app = CreateApp(toolDirectory.Path);
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        using var response = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new[]
                {
                    new
                    {
                        role = "user",
                        content = "Run a Hello World program in Python and verify stdout equals \"Hello, world!\"."
                    }
                },
                tools = new[]
                {
                    new
                    {
                        type = "function",
                        function = new
                        {
                            name = "lattice_run_generated_program",
                            parameters = new
                            {
                                type = "object",
                                properties = new
                                {
                                    subject = new { type = "string" },
                                    language = new { type = "string" },
                                    expectedOutput = new { type = "string" }
                                },
                                required = new[] { "subject", "language" }
                            }
                        }
                    }
                }
            });
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var choice = document.RootElement.GetProperty("choices")[0];
        Assert.Equal("tool_calls", choice.GetProperty("finish_reason").GetString());
        var toolCall = Assert.Single(choice.GetProperty("message").GetProperty("tool_calls").EnumerateArray());
        using var arguments = JsonDocument.Parse(
            toolCall.GetProperty("function").GetProperty("arguments").GetString()!);

        Assert.Equal("python", arguments.RootElement.GetProperty("language").GetString());
        Assert.Equal("\"Hello, world!\"", arguments.RootElement.GetProperty("expectedOutput").GetString());
        Assert.Contains(
            "Hello World",
            arguments.RootElement.GetProperty("subject").GetString(),
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Chat_completions_offer_client_run_generated_program_function_and_consume_structured_process_results()
    {
        using var toolDirectory = new TemporaryClientRunGeneratedProgramToolDirectory();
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
                    name = "lattice_run_generated_program",
                    parameters = new
                    {
                        type = "object",
                        properties = new
                        {
                            subject = new { type = "string" },
                            language = new { type = "string" },
                            expectedOutput = new { type = "string" },

                        },
                        required = new[] { "subject", "language" }
                    }
                }
            }
        };

        using var firstResponse = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new[] { new { role = "user", content = "Run Pong in Python and verify stdout equals \"pong window closed\"." } },
                tools = advertisedTools
            });
        firstResponse.EnsureSuccessStatusCode();

        using var firstDocument = JsonDocument.Parse(await firstResponse.Content.ReadAsStringAsync());
        var firstChoice = firstDocument.RootElement.GetProperty("choices")[0];
        var firstMessage = firstChoice.GetProperty("message");
        var toolCall = firstMessage.GetProperty("tool_calls")[0];
        var callId = toolCall.GetProperty("id").GetString();

        Assert.Equal("tool_calls", firstChoice.GetProperty("finish_reason").GetString());
        Assert.Equal(
            "lattice_run_generated_program",
            toolCall.GetProperty("function").GetProperty("name").GetString());

        using var arguments = JsonDocument.Parse(
            toolCall.GetProperty("function").GetProperty("arguments").GetString()!);
        Assert.Equal("Pong", arguments.RootElement.GetProperty("subject").GetString());
        Assert.Equal("python", arguments.RootElement.GetProperty("language").GetString());
        Assert.Equal("\"pong window closed\"", arguments.RootElement.GetProperty("expectedOutput").GetString());

        var executionReport = JsonSerializer.Serialize(new
        {
            status = "exited",
            fileName = "pong.py",
            language = "python",
            interpreter = "python",
            exitCode = 0,
            exitCodeText = "0",
            signal = (string?)null,
            error = string.Empty,
            stdout = "pong window closed",
            acceptanceAssessment = "passed",
            stderr = string.Empty,
            stdoutTruncated = false,
            stderrTruncated = false,
            durationMs = 125
        });

        using var followUpResponse = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new object[]
                {
                    new { role = "user", content = "Run Pong in Python and verify stdout equals \"pong window closed\"." },
                    firstMessage.Clone(),
                    new
                    {
                        role = "tool",
                        tool_call_id = callId,
                        name = "lattice_run_generated_program",
                        content = executionReport
                    }
                },
                tools = advertisedTools
            });
        var followUpBody = await followUpResponse.Content.ReadAsStringAsync();
        Assert.True(
            followUpResponse.IsSuccessStatusCode,
            $"Tool-result follow-up returned HTTP {(int)followUpResponse.StatusCode}: {followUpBody}");

        using var followUpDocument = JsonDocument.Parse(followUpBody);
        var followUpChoice = followUpDocument.RootElement.GetProperty("choices")[0];
        var finalContent = followUpChoice.GetProperty("message").GetProperty("content").GetString();

        Assert.Equal("stop", followUpChoice.GetProperty("finish_reason").GetString());
        Assert.Contains("The explicitly requested stdout criterion passed.", finalContent, StringComparison.Ordinal);
        Assert.Contains("does not verify broader application behavior", finalContent, StringComparison.Ordinal);
        Assert.Contains("Execution report:", finalContent, StringComparison.Ordinal);
        Assert.Contains("\"exitCode\":0", finalContent, StringComparison.Ordinal);
        Assert.Contains("\"stdout\":\"pong window closed\"", finalContent, StringComparison.Ordinal);
        Assert.Contains("\"durationMs\":125", finalContent, StringComparison.Ordinal);
        Assert.False(
            followUpChoice.GetProperty("message").TryGetProperty("tool_calls", out _));

        var failedExecutionReport = JsonSerializer.Serialize(new
        {
            status = "exited",
            fileName = "pong.py",
            language = "python",
            interpreter = "python",
            exitCode = 7,
            exitCodeText = "7",
            signal = (string?)null,
            error = string.Empty,
            stdout = string.Empty,
            stderr = "AssertionError: expected 2, got 3",
            stdoutTruncated = false,
            stderrTruncated = false,
            durationMs = 80
        });

        using var failedFollowUpResponse = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new object[]
                {
                    new { role = "user", content = "Run Pong in Python and verify stdout equals \"pong window closed\"." },
                    firstMessage.Clone(),
                    new
                    {
                        role = "tool",
                        tool_call_id = callId,
                        name = "lattice_run_generated_program",
                        content = failedExecutionReport
                    }
                },
                tools = advertisedTools
            });
        failedFollowUpResponse.EnsureSuccessStatusCode();

        using var failedFollowUpDocument = JsonDocument.Parse(
            await failedFollowUpResponse.Content.ReadAsStringAsync());
        var failedChoice = failedFollowUpDocument.RootElement.GetProperty("choices")[0];
        var failedContent = failedChoice.GetProperty("message").GetProperty("content").GetString();

        Assert.Equal("stop", failedChoice.GetProperty("finish_reason").GetString());
        Assert.Contains(
            "The program process exited with a non-zero or unavailable exit code.",
            failedContent,
            StringComparison.Ordinal);
        Assert.Contains("\"exitCode\":7", failedContent, StringComparison.Ordinal);
        Assert.False(failedChoice.GetProperty("message").TryGetProperty("tool_calls", out _));

        var failedAcceptanceReport = JsonSerializer.Serialize(new
        {
            status = "exited",
            fileName = "pong.py",
            language = "python",
            interpreter = "python",
            exitCode = 0,
            exitCodeText = "0",
            acceptanceAssessment = "failed",
            signal = (string?)null,
            error = string.Empty,
            stdout = "unexpected output",
            stderr = string.Empty,
            stdoutTruncated = false,
            stderrTruncated = false,
            durationMs = 92
        });

        using var failedAcceptanceResponse = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new object[]
                {
                    new { role = "user", content = "Run Pong in Python and verify stdout equals \"pong window closed\"." },
                    firstMessage.Clone(),
                    new
                    {
                        role = "tool",
                        tool_call_id = callId,
                        name = "lattice_run_generated_program",
                        content = failedAcceptanceReport
                    }
                },
                tools = advertisedTools
            });
        failedAcceptanceResponse.EnsureSuccessStatusCode();

        using var failedAcceptanceDocument = JsonDocument.Parse(
            await failedAcceptanceResponse.Content.ReadAsStringAsync());
        var failedAcceptanceChoice = failedAcceptanceDocument.RootElement.GetProperty("choices")[0];
        var failedAcceptanceContent = failedAcceptanceChoice.GetProperty("message").GetProperty("content").GetString();

        Assert.Equal("stop", failedAcceptanceChoice.GetProperty("finish_reason").GetString());
        Assert.Contains(
            "The process ran, but its stdout did not match the explicitly requested value.",
            failedAcceptanceContent,
            StringComparison.Ordinal);
        Assert.Contains("\"acceptanceAssessment\":\"failed\"", failedAcceptanceContent, StringComparison.Ordinal);
        Assert.False(failedAcceptanceChoice.GetProperty("message").TryGetProperty("tool_calls", out _));
    }

    [Fact]
    public async Task Client_run_generated_program_function_does_not_intercept_unsupported_languages()
    {
        using var toolDirectory = new TemporaryClientRunGeneratedProgramToolDirectory();
        await using var app = CreateApp(toolDirectory.Path);
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        using var response = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new[] { new { role = "user", content = "Run a poem in English." } },
                tools = new[]
                {
                    new
                    {
                        type = "function",
                        function = new
                        {
                            name = "lattice_run_generated_program",
                            parameters = new
                            {
                                type = "object",
                                properties = new
                                {
                                    subject = new { type = "string" },
                                    language = new { type = "string" },
                                    expectedOutput = new { type = "string" },

                                },
                                required = new[] { "subject", "language" }
                            }
                        }
                    }
                }
            });
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var choice = document.RootElement.GetProperty("choices")[0];

        Assert.Equal("stop", choice.GetProperty("finish_reason").GetString());
        Assert.False(choice.GetProperty("message").TryGetProperty("tool_calls", out _));
    }

    [Fact]
    public async Task Chat_completions_return_a_function_tool_call_for_a_matching_manifest_intent()
    {
        using var toolDirectory = new TemporaryToolDirectory();
        await using var app = CreateApp(toolDirectory.Path);
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        using var response = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new[] { new { role = "user", content = "Echo hello from Lattice." } },
                tools = new[]
                {
                    new
                    {
                        type = "function",
                        function = new
                        {
                            name = "echo",
                            description = "Echoes a message.",
                            parameters = new
                            {
                                type = "object",
                                properties = new { message = new { type = "string" } },
                                required = new[] { "message" }
                            }
                        }
                    }
                }
            });
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var choice = document.RootElement.GetProperty("choices")[0];
        var message = choice.GetProperty("message");
        var toolCall = message.GetProperty("tool_calls")[0];

        Assert.Equal("tool_calls", choice.GetProperty("finish_reason").GetString());
        Assert.Equal("assistant", message.GetProperty("role").GetString());
        Assert.Equal(JsonValueKind.Null, message.GetProperty("content").ValueKind);
        Assert.Equal("function", toolCall.GetProperty("type").GetString());
        Assert.Equal("echo", toolCall.GetProperty("function").GetProperty("name").GetString());

        using var arguments = JsonDocument.Parse(
            toolCall.GetProperty("function").GetProperty("arguments").GetString()!);
        Assert.Equal(
            "hello from Lattice",
            arguments.RootElement.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Chat_completions_return_multiple_tool_calls_for_explicitly_separated_intents()
    {
        using var toolDirectory = new TemporaryToolDirectory();
        await using var app = CreateApp(toolDirectory.Path);
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        using var response = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new[] { new { role = "user", content = "Echo first; Echo second" } },
                tools = new[]
                {
                    new
                    {
                        type = "function",
                        function = new
                        {
                            name = "echo",
                            parameters = new
                            {
                                type = "object",
                                properties = new { message = new { type = "string" } },
                                required = new[] { "message" }
                            }
                        }
                    }
                }
            });
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var choice = document.RootElement.GetProperty("choices")[0];
        var calls = choice.GetProperty("message").GetProperty("tool_calls");

        Assert.Equal("tool_calls", choice.GetProperty("finish_reason").GetString());
        Assert.Equal(2, calls.GetArrayLength());
        Assert.NotEqual(
            calls[0].GetProperty("id").GetString(),
            calls[1].GetProperty("id").GetString());

        using var firstArguments = JsonDocument.Parse(
            calls[0].GetProperty("function").GetProperty("arguments").GetString()!);
        using var secondArguments = JsonDocument.Parse(
            calls[1].GetProperty("function").GetProperty("arguments").GetString()!);

        Assert.Equal("first", firstArguments.RootElement.GetProperty("message").GetString());
        Assert.Equal("second", secondArguments.RootElement.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Chat_completions_do_not_partially_emit_multiple_tool_calls_when_a_clause_is_unrecognized()
    {
        using var toolDirectory = new TemporaryToolDirectory();
        await using var app = CreateApp(toolDirectory.Path);
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        using var response = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new[] { new { role = "user", content = "Echo first; tell me a story" } },
                tools = new[]
                {
                    new
                    {
                        type = "function",
                        function = new
                        {
                            name = "echo",
                            parameters = new
                            {
                                type = "object",
                                properties = new { message = new { type = "string" } },
                                required = new[] { "message" }
                            }
                        }
                    }
                }
            });
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var choice = document.RootElement.GetProperty("choices")[0];

        Assert.Equal("stop", choice.GetProperty("finish_reason").GetString());
        Assert.False(choice.GetProperty("message").TryGetProperty("tool_calls", out _));
    }

    [Fact]
    public async Task Chat_completions_honor_a_forced_function_tool_choice()
    {
        using var toolDirectory = new TemporaryToolDirectory();
        await using var app = CreateApp(toolDirectory.Path);
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        using var response = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new[] { new { role = "user", content = "Echo hello from Lattice." } },
                tools = new[]
                {
                    new
                    {
                        type = "function",
                        function = new
                        {
                            name = "echo",
                            parameters = new
                            {
                                type = "object",
                                properties = new { message = new { type = "string" } },
                                required = new[] { "message" }
                            }
                        }
                    }
                },
                tool_choice = new
                {
                    type = "function",
                    function = new { name = "echo" }
                }
            });
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var choice = document.RootElement.GetProperty("choices")[0];

        Assert.Equal("tool_calls", choice.GetProperty("finish_reason").GetString());
        Assert.Equal(
            "echo",
            choice.GetProperty("message").GetProperty("tool_calls")[0]
                .GetProperty("function").GetProperty("name").GetString());
    }

    [Fact]
    public async Task Chat_completions_reject_a_forced_function_that_does_not_match_the_resolved_intent()
    {
        using var toolDirectory = new TemporaryToolDirectory();
        await using var app = CreateApp(toolDirectory.Path);
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        using var response = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new[] { new { role = "user", content = "Echo hello from Lattice." } },
                tools = new[]
                {
                    new
                    {
                        type = "function",
                        function = new
                        {
                            name = "echo",
                            parameters = new
                            {
                                type = "object",
                                properties = new { message = new { type = "string" } },
                                required = new[] { "message" }
                            }
                        }
                    }
                },
                tool_choice = new
                {
                    type = "function",
                    function = new { name = "another_function" }
                }
            });

        Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Chat_completions_reject_required_tool_choice_when_no_intent_matches()
    {
        using var toolDirectory = new TemporaryToolDirectory();
        await using var app = CreateApp(toolDirectory.Path);
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        using var response = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new[] { new { role = "user", content = "Tell me a story." } },
                tools = new[]
                {
                    new
                    {
                        type = "function",
                        function = new
                        {
                            name = "echo",
                            parameters = new
                            {
                                type = "object",
                                properties = new { message = new { type = "string" } },
                                required = new[] { "message" }
                            }
                        }
                    }
                },
                tool_choice = "required"
            });

        Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Chat_completions_do_not_select_a_tool_that_was_not_advertised()
    {
        using var toolDirectory = new TemporaryToolDirectory();
        await using var app = CreateApp(toolDirectory.Path);
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        using var response = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new[] { new { role = "user", content = "Echo hello." } },
                tools = new[]
                {
                    new
                    {
                        type = "function",
                        function = new { name = "other_function", parameters = new { type = "object" } }
                    }
                }
            });
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var choice = document.RootElement.GetProperty("choices")[0];

        Assert.Equal("stop", choice.GetProperty("finish_reason").GetString());
        Assert.False(choice.GetProperty("message").TryGetProperty("tool_calls", out _));
    }

    [Theory]
    [InlineData("none", false, null)]
    [InlineData("auto", false, null)]
    [InlineData("required", true, null)]
    public void TryGetToolChoice_parses_string_choices(
        string choice,
        bool expectedRequired,
        string? expectedFunction)
    {
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(choice));

        var valid = OpenAiToolCallResolver.TryGetToolChoice(
            document.RootElement,
            out var requiresTool,
            out var forcedFunctionName,
            out var error);

        Assert.True(valid);
        Assert.Equal(expectedRequired, requiresTool);
        Assert.Equal(expectedFunction, forcedFunctionName);
        Assert.Null(error);
    }

    [Fact]
    public void TryGetToolChoice_rejects_unknown_string_choice()
    {
        using var document = JsonDocument.Parse("\"sometimes\"");

        var valid = OpenAiToolCallResolver.TryGetToolChoice(
            document.RootElement,
            out _,
            out _,
            out var error);

        Assert.False(valid);
        Assert.Contains("tool_choice", error);
    }

    [Fact]
    public void TryGetToolChoice_reads_forced_function_name()
    {
        using var document = JsonDocument.Parse("""
            { "type": "function", "function": { "name": "echo" } }
            """);

        var valid = OpenAiToolCallResolver.TryGetToolChoice(
            document.RootElement,
            out var requiresTool,
            out var forcedFunctionName,
            out var error);

        Assert.True(valid);
        Assert.True(requiresTool);
        Assert.Equal("echo", forcedFunctionName);
        Assert.Null(error);
    }

}
