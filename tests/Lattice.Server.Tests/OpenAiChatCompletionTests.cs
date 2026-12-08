using System.Net.Http.Json;
using System.Text.Json;
using Lattice.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace Lattice.Server.Tests;

public sealed class OpenAiChatCompletionTests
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

    [Fact]
    public async Task Chat_completions_replay_user_messages_in_one_lattice_session()
    {
        await using var app = CreateApp();
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        using var response = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new[]
                {
                    new { role = "user", content = "Fido is a dog." },
                    new { role = "assistant", content = "Stored fact." },
                    new { role = "user", content = "Is Fido a dog?" }
                }
            });
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var message = document.RootElement.GetProperty("choices")[0].GetProperty("message");
        var content = message.GetProperty("content").GetString();
        var reasoning = message.GetProperty("reasoning_content").GetString();

        Assert.Equal("Yes.", content);
        Assert.DoesNotContain("Stored fact:", reasoning);
        Assert.Contains("supporting: 1", reasoning);
        Assert.Equal("chat.completion", document.RootElement.GetProperty("object").GetString());
    }

    [Fact]
    public async Task Chat_completions_return_criteria_assessment_for_the_current_tool_result_round_trip()
    {
        var toolsDirectory = System.IO.Path.GetFullPath(
            System.IO.Path.Combine(AppContext.BaseDirectory, "../../../../tools"));
        await using var app = CreateApp(toolsDirectory);
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        const string processOutput = "Test summary: 1 passed, 0 failed, 0 skipped.";
        var processArguments = JsonSerializer.Serialize(new
        {
            command = "dotnet test",
            timeoutSeconds = 120
        });
        var testArguments = JsonSerializer.Serialize(new
        {
            output = processOutput,
            status = "completed",
            exitCode = 0,
            truncated = false
        });
        var processResult = JsonSerializer.Serialize(new
        {
            status = "completed",
            exitCode = 0,
            stdout = processOutput,
            truncated = false
        });
        var testResult = JsonSerializer.Serialize(new
        {
            verificationAssessment = "passed",
            goalAssessment = "unverified"
        });

        using var response = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new object[]
                {
                    new { role = "user", content = "run command dotnet test" },
                    new
                    {
                        role = "assistant",
                        content = (string?)null,
                        tool_calls = new[]
                        {
                            new
                            {
                                id = "call_process",
                                type = "function",
                                function = new
                                {
                                    name = "lattice_process",
                                    arguments = processArguments
                                }
                            }
                        }
                    },
                    new
                    {
                        role = "tool",
                        tool_call_id = "call_process",
                        name = "lattice_process",
                        content = processResult
                    },
                    new { role = "user", content = "assess test results for the latest run" },
                    new
                    {
                        role = "assistant",
                        content = (string?)null,
                        tool_calls = new[]
                        {
                            new
                            {
                                id = "call_test_results",
                                type = "function",
                                function = new
                                {
                                    name = "lattice_test_results",
                                    arguments = testArguments
                                }
                            }
                        }
                    },
                    new
                    {
                        role = "tool",
                        tool_call_id = "call_test_results",
                        name = "lattice_test_results",
                        content = testResult
                    }
                },
                tools = new[]
                {
                    new
                    {
                        type = "function",
                        function = new
                        {
                            name = "lattice_test_results",
                            parameters = new
                            {
                                type = "object",
                                properties = new
                                {
                                    output = new { type = "string" },
                                    status = new { type = "string" },
                                    exitCode = new { type = "number" },
                                    truncated = new { type = "boolean" }
                                },
                                required = new[] { "output", "status", "exitCode", "truncated" }
                            }
                        }
                    }
                },
                lattice = new
                {
                    criteria = new[]
                    {
                        new
                        {
                            id = "tests-pass",
                            description = "The requested test suite passes.",
                            isRequired = true
                        }
                    },
                    mappings = new[]
                    {
                        new
                        {
                            criterionId = "tests-pass",
                            toolId = "lattice_test_results",
                            attributeName = "verification-assessment",
                            satisfiedValue = new { kind = "String", text = "passed" },
                            failedValue = new { kind = "String", text = "failed" },
                            partialValue = new { kind = "String", text = "partial" }
                        }
                    }
                }
            });
        var responseBody = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, responseBody);

        using var document = JsonDocument.Parse(responseBody);
        var message = document.RootElement.GetProperty("choices")[0].GetProperty("message");
        var assessment = message.GetProperty("acceptance_criteria");

        Assert.Equal("Verified", assessment.GetProperty("goalStatus").GetString());
        var criterion = Assert.Single(assessment.GetProperty("criteria").EnumerateArray());
        Assert.Equal("tests-pass", criterion.GetProperty("id").GetString());
        Assert.Equal("Satisfied", criterion.GetProperty("status").GetString());
        Assert.Equal(
            "call_test_results",
            criterion.GetProperty("evidence")[0].GetProperty("toolCallId").GetString());
    }

    [Fact]
    public async Task Chat_completions_only_include_the_latest_turn_in_reasoning_when_history_is_replayed()
    {
        await using var app = CreateApp();
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        using var response = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new object[]
                {
                    new { role = "user", content = "Fido is a dog. Is Fido a dog?" },
                    new { role = "assistant", content = "Yes." },
                    new { role = "user", content = "Fido is a dog. Is Fido a dog?" },
                    new { role = "assistant", content = "Yes." },
                    new { role = "user", content = "Fido is a dog. Is Fido a dog?" }
                }
            });
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var message = document.RootElement.GetProperty("choices")[0].GetProperty("message");
        var content = message.GetProperty("content").GetString();
        var reasoning = message.GetProperty("reasoning_content").GetString();

        Assert.Equal("Yes.", content);
        Assert.Equal(
            1,
            reasoning!.Split("Stored fact: dog(fido)", StringSplitOptions.None).Length - 1);
        Assert.Equal(
            1,
            reasoning.Split("Evaluated the question against available evidence", StringSplitOptions.None).Length - 1);
        Assert.Contains("supporting: 1", reasoning);
    }

    [Fact]
    public async Task Chat_completions_acknowledge_a_standalone_stored_fact()
    {
        await using var app = CreateApp();
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        using var response = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new[]
                {
                    new { role = "user", content = "Fido is a dog." }
                }
            });
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var message = document.RootElement.GetProperty("choices")[0].GetProperty("message");
        var content = message.GetProperty("content").GetString();

        Assert.Equal("Stored fact: dog(fido)", content);
    }

    [Fact]
    public async Task Chat_completions_keep_stored_fact_acknowledgement_in_reasoning_when_answering_same_message()
    {
        await using var app = CreateApp();
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        using var response = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new[]
                {
                    new { role = "user", content = "Fido is a dog. Is Fido a dog?" }
                }
            });
        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var message = document.RootElement.GetProperty("choices")[0].GetProperty("message");
        var content = message.GetProperty("content").GetString();
        var reasoning = message.GetProperty("reasoning_content").GetString();

        Assert.Equal("Yes.", content);
        Assert.DoesNotContain("Stored fact:", content);
        Assert.Contains("Stored fact: dog(fido)", reasoning);
        Assert.Contains("supporting: 1", reasoning);
    }

    [Fact]
    public async Task Chat_completions_support_server_sent_event_streaming()
    {
        await using var app = CreateApp();
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        using var response = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                stream = true,
                messages = new[]
                {
                    new { role = "user", content = "Fido is a dog." },
                    new { role = "user", content = "Is Fido a dog?" }
                }
            });
        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync();

        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("data: [DONE]", content);
        Assert.Contains("\"reasoning_content\":", content);
        Assert.DoesNotContain("Stored fact: dog(fido)", content);
        Assert.Contains("supporting: 1", content);
        Assert.Contains("Yes.", content);
    }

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
    public async Task Chat_completions_stream_multiple_tool_calls_with_stable_indices()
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
                stream = true,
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

        var content = await response.Content.ReadAsStringAsync();

        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("\"index\":0", content);
        Assert.Contains("\"index\":1", content);
        Assert.Contains("\"finish_reason\":\"tool_calls\"", content);
        Assert.Contains("data: [DONE]", content);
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

    [Fact]
    public async Task Chat_completions_reject_a_tool_result_without_a_matching_call_id()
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
                    new { role = "user", content = "Multiply that by 5." },
                    new { role = "tool", tool_call_id = "unknown_call", content = "36" }
                }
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

    [Fact]
    public async Task Chat_completions_stream_tool_calls_using_openai_chunk_fields()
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
                stream = true,
                messages = new[] { new { role = "user", content = "Echo streaming works." } },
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

        var content = await response.Content.ReadAsStringAsync();

        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("\"tool_calls\"", content);
        Assert.Contains("\"finish_reason\":\"tool_calls\"", content);
        Assert.Contains("data: [DONE]", content);
    }

    [Fact]
    public async Task Chat_completions_reject_a_tool_schema_with_a_mismatched_argument_type()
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
                                properties = new { message = new { type = "number" } },
                                required = new[] { "message" }
                            }
                        }
                    }
                }
            });
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadAsStringAsync();
        Assert.Contains("parameter schema is incompatible", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Chat_completions_reject_a_schema_that_requires_unknown_arguments()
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
                                properties = new
                                {
                                    message = new { type = "string" },
                                    required_extra = new { type = "string" }
                                },
                                required = new[] { "message", "required_extra" }
                            }
                        }
                    }
                }
            });
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadAsStringAsync();
        Assert.Contains("parameter schema is incompatible", error, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("test-suite", "satisfied", "Verified", "Satisfied", "Satisfied", true)]
    [InlineData("test-suite", "failed", "Failed", "Failed", "Failed", true)]
    [InlineData("test-suite", "partial", "PartiallyVerified", "PartiallySatisfied", "Partial", true)]
    [InlineData("test-suite", "inconclusive", "Unverified", "Unverified", "Inconclusive", true)]
    [InlineData("sorting", "satisfied", "Unverified", "Unverified", "Satisfied", false)]
    public async Task Chat_completions_apply_only_declared_verifier_coverage(
        string criterionKind,
        string outcome,
        string expectedGoalStatus,
        string expectedCriterionStatus,
        string expectedVerifierOutcome,
        bool claimIsAuthorized)
    {
        using var toolDirectory = new TemporaryVerifierToolDirectory();
        await using var app = CreateApp(toolDirectory.Path);
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        const string toolArguments = """{"criterionId":"tests-pass"}""";
        var toolResult = $$"""{"criterionId":"tests-pass","outcome":"{{outcome}}"}""";

        using var response = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new object[]
                {
                    new { role = "user", content = "verify test suite for criterion tests-pass" },
                    new
                    {
                        role = "assistant",
                        content = (string?)null,
                        tool_calls = new[]
                        {
                            new
                            {
                                id = "call_verifier",
                                type = "function",
                                function = new
                                {
                                    name = "test-suite.verifier",
                                    arguments = toolArguments
                                }
                            }
                        }
                    },
                    new
                    {
                        role = "tool",
                        tool_call_id = "call_verifier",
                        name = "test-suite.verifier",
                        content = toolResult
                    }
                },
                tools = new[]
                {
                    new
                    {
                        type = "function",
                        function = new
                        {
                            name = "test-suite.verifier",
                            parameters = new
                            {
                                type = "object",
                                properties = new
                                {
                                    criterionId = new { type = "string" }
                                },
                                required = new[] { "criterionId" }
                            }
                        }
                    }
                },
                lattice = new
                {
                    criteria = new[]
                    {
                        new
                        {
                            id = "tests-pass",
                            description = "The requested test suite passes.",
                            isRequired = true,
                            kind = criterionKind
                        }
                    },
                    mappings = Array.Empty<object>()
                }
            });

        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);

        using var document = JsonDocument.Parse(body);
        var assessment = document.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message")
            .GetProperty("acceptance_criteria");

        Assert.Equal(expectedGoalStatus, assessment.GetProperty("goalStatus").GetString());
        var criterion = Assert.Single(assessment.GetProperty("criteria").EnumerateArray());
        Assert.Equal(criterionKind, criterion.GetProperty("kind").GetString());
        Assert.Equal(expectedCriterionStatus, criterion.GetProperty("status").GetString());

        var results = assessment.GetProperty("verificationResults").EnumerateArray().ToArray();
        if (!claimIsAuthorized)
        {
            Assert.Empty(results);
            return;
        }

        var result = Assert.Single(results);
        Assert.Equal("tests-pass", result.GetProperty("criterionId").GetString());
        Assert.Equal("test-suite-summary", result.GetProperty("verifierId").GetString());
        Assert.Equal("TestSuite", result.GetProperty("resultKind").GetString());
        Assert.Equal(expectedVerifierOutcome, result.GetProperty("outcome").GetString());
        Assert.Equal("test-suite.verifier", result.GetProperty("toolId").GetString());
        Assert.Equal("call_verifier", result.GetProperty("toolCallId").GetString());
        Assert.Equal("test-suite", result.GetProperty("criterionKind").GetString());
        Assert.True(result.GetProperty("freshUntil").GetDateTimeOffset() >
                    result.GetProperty("observedAt").GetDateTimeOffset());
    }

    private static WebApplication CreateApp(string? toolsDirectory = null) =>
        LatticeServer.Build(
            [],
            builder =>
            {
                builder.WebHost.UseTestServer();
                builder.Configuration["LATTICE_SERVER_API_KEY"] = "test-secret";

                if (toolsDirectory is not null)
                {
                    builder.Configuration["LATTICE_TOOLS_DIR"] = toolsDirectory;
                }
            });

    private static HttpClient CreateAuthorizedClient(WebApplication app)
    {
        var client = app.GetTestClient();
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "test-secret");
        return client;
    }

    [Fact]
    public async Task Chat_completions_do_not_reuse_historical_verifier_results_for_new_criteria()
    {
        using var toolDirectory = new TemporaryVerifierToolDirectory();
        await using var app = CreateApp(toolDirectory.Path);
        await app.StartAsync();

        using var http = CreateAuthorizedClient(app);
        const string toolArguments = """{"criterionId":"tests-pass"}""";
        const string toolResult = """{"criterionId":"tests-pass","outcome":"satisfied"}""";

        using var response = await http.PostAsJsonAsync(
            "/v1/chat/completions",
            new
            {
                model = "lattice-next",
                messages = new object[]
                {
                    new { role = "user", content = "verify test suite for criterion tests-pass" },
                    new
                    {
                        role = "assistant",
                        content = (string?)null,
                        tool_calls = new[]
                        {
                            new
                            {
                                id = "call_old_verifier",
                                type = "function",
                                function = new
                                {
                                    name = "test-suite.verifier",
                                    arguments = toolArguments
                                }
                            }
                        }
                    },
                    new
                    {
                        role = "tool",
                        tool_call_id = "call_old_verifier",
                        name = "test-suite.verifier",
                        content = toolResult
                    },
                    new { role = "user", content = "The sky is blue." }
                },
                tools = new[]
                {
                    new
                    {
                        type = "function",
                        function = new
                        {
                            name = "test-suite.verifier",
                            parameters = new
                            {
                                type = "object",
                                properties = new
                                {
                                    criterionId = new { type = "string" }
                                },
                                required = new[] { "criterionId" }
                            }
                        }
                    }
                },
                lattice = new
                {
                    criteria = new[]
                    {
                        new
                        {
                            id = "tests-pass",
                            description = "The requested test suite passes.",
                            isRequired = true,
                            kind = "test-suite"
                        }
                    },
                    mappings = Array.Empty<object>()
                }
            });

        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);

        using var document = JsonDocument.Parse(body);
        var assessment = document.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message")
            .GetProperty("acceptance_criteria");

        Assert.Equal("Unverified", assessment.GetProperty("goalStatus").GetString());
        Assert.Equal("Unverified", Assert.Single(
            assessment.GetProperty("criteria").EnumerateArray()).GetProperty("status").GetString());
        Assert.Empty(assessment.GetProperty("verificationResults").EnumerateArray());
    }

    private sealed class TemporaryVerifierToolDirectory : IDisposable
    {
        public TemporaryVerifierToolDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"lattice-server-verifier-{Guid.NewGuid():N}");
            var toolPath = Directory.CreateDirectory(
                System.IO.Path.Combine(Path, "test-suite-verifier"));

            File.WriteAllText(
                System.IO.Path.Combine(toolPath.FullName, "tool.json"),
                """
                {
                  "protocolVersion": 1,
                  "id": "test-suite.verifier",
                  "name": "Test suite verifier",
                  "description": "Reports one bounded test-suite claim.",
                  "command": "python",
                  "arguments": ["main.py"],
                  "inputs": [
                    {
                      "name": "criterionId",
                      "description": "The exact acceptance criterion assessed.",
                      "type": "string",
                      "required": true
                    }
                  ],
                  "permissions": [],
                  "clientOnly": true,
                  "verificationCapabilities": [
                    {
                      "id": "test-suite-summary",
                      "resultKind": "test-suite",
                      "criterionKinds": ["test-suite"],
                      "criterionIdProperty": "criterionId",
                      "outcomeProperty": "outcome",
                      "freshnessSeconds": 300
                    }
                  ],
                  "intents": [
                    {
                      "pattern": "verify test suite for criterion {criterionId:text}",
                      "arguments": {
                        "criterionId": "$criterionId"
                      },
                      "response": "Verifier report: {result}"
                    }
                  ]
                }
                """);

            File.WriteAllText(
                System.IO.Path.Combine(toolPath.FullName, "main.py"),
                "raise SystemExit(99)  # The server must never execute this client-only tool.");
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
    }

    private sealed class TemporaryCalculatorToolDirectory : IDisposable
    {
        public TemporaryCalculatorToolDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"lattice-server-calculator-{Guid.NewGuid():N}");
            var toolPath = Directory.CreateDirectory(System.IO.Path.Combine(Path, "calculator"));

            File.WriteAllText(
                System.IO.Path.Combine(toolPath.FullName, "tool.json"),
                """
                {
                  "protocolVersion": 1,
                  "id": "calculator",
                  "name": "Calculator",
                  "description": "Performs exact decimal arithmetic.",
                  "command": "python",
                  "arguments": ["main.py"],
                  "inputs": [
                    { "name": "left", "description": "Left operand.", "type": "number", "required": true },
                    { "name": "operation", "description": "Operation.", "type": "string", "required": true },
                    { "name": "right", "description": "Right operand.", "type": "number", "required": true }
                  ],
                  "permissions": [],
                  "intents": [
                    {
                      "pattern": "what is {left:number} multiplied by {right:number}",
                      "arguments": { "left": "$left", "operation": "multiply", "right": "$right" },
                      "response": "{left} multiplied by {right} is {result}."
                    },
                    {
                      "pattern": "multiply that by {right:number}",
                      "arguments": { "left": "$previous", "operation": "multiply", "right": "$right" },
                      "response": "{left} multiplied by {right} is {result}."
                    }
                  ]
                }
                """);

            File.WriteAllText(
                System.IO.Path.Combine(toolPath.FullName, "main.py"),
                "print('not invoked by this test')");
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
    }

    private sealed class TemporaryClientGeneratedProgramToolDirectory : IDisposable
    {
        public TemporaryClientGeneratedProgramToolDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"lattice-server-client-generated-program-{Guid.NewGuid():N}");
            var toolPath = Directory.CreateDirectory(
                System.IO.Path.Combine(Path, "client-generated-program"));

            File.WriteAllText(
                System.IO.Path.Combine(toolPath.FullName, "tool.json"),
                """
                {
                  "protocolVersion": 1,
                  "id": "lattice_save_generated_program",
                  "name": "lattice_save_generated_program",
                  "description": "Client-only generated program writer.",
                  "command": "python",
                  "arguments": ["main.py"],
                  "inputs": [
                    { "name": "subject", "description": "Program subject.", "type": "string", "required": true },
                    { "name": "language", "description": "Target language.", "type": "string", "required": true }
                  ],
                  "permissions": ["write"],
                  "clientOnly": true,
                  "intents": [
                    {
                      "pattern": "write {subject:text} in python",
                      "arguments": { "subject": "$subject", "language": "python" },
                      "response": "The client reported: {result}."
                    }
                  ]
                }
                """);

            File.WriteAllText(
                System.IO.Path.Combine(toolPath.FullName, "main.py"),
                "# Client-side tools are never executed by Lattice.Server.");
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
    }

    private sealed class TemporaryClientRunGeneratedProgramToolDirectory : IDisposable
    {
        public TemporaryClientRunGeneratedProgramToolDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"lattice-server-client-run-generated-program-{Guid.NewGuid():N}");
            var toolPath = Directory.CreateDirectory(
                System.IO.Path.Combine(Path, "client-run-generated-program"));

            File.WriteAllText(
                System.IO.Path.Combine(toolPath.FullName, "tool.json"),
                """
                {
                  "protocolVersion": 1,
                  "id": "lattice_run_generated_program",
                  "name": "lattice_run_generated_program",
                  "description": "Client-only generated program runner.",
                  "command": "python",
                  "arguments": ["main.py"],
                  "inputs": [
                    { "name": "subject", "description": "Program subject.", "type": "string", "required": true },
                    { "name": "language", "description": "Target language.", "type": "string", "required": true },
                    { "name": "expectedOutput", "description": "Expected output.", "type": "string", "required": false }
                  ],
                  "permissions": ["write"],
                  "clientOnly": true,
                  "observationBindings": [
                    { "property": "status", "subject": "generated-program-run", "attribute": "execution-status", "type": "string", "freshnessSeconds": 300 },
                    { "property": "fileName", "subject": "generated-program-run", "attribute": "file-name", "type": "string", "freshnessSeconds": 300 },
                    { "property": "exitCodeText", "subject": "generated-program-run", "attribute": "exit-code-text", "type": "string", "freshnessSeconds": 300 },
                    { "property": "stdout", "subject": "generated-program-run", "attribute": "standard-output", "type": "string", "freshnessSeconds": 300 },
                    { "property": "stderr", "subject": "generated-program-run", "attribute": "standard-error", "type": "string", "freshnessSeconds": 300 },
                    { "property": "durationMs", "subject": "generated-program-run", "attribute": "duration-milliseconds", "type": "number", "freshnessSeconds": 300 }
                  ],
                  "intents": [
                    {
                      "pattern": "run {subject:text} in python",
                      "arguments": { "subject": "$subject", "language": "python" },
                      "response": "Execution report: {result}",
                      "responseCases": [
                        {"when":{"status":"exited","exitCodeText":"0"},"response":"Program execution succeeded. This does not verify broader application behavior. Execution report: {result}"},
                        {"when":{"status":"exited"},"response":"The program process exited with a non-zero or unavailable exit code. Execution report: {result}"},
                        {"when":{"status":"timed-out"},"response":"The program exceeded the execution time limit and was terminated. Execution report: {result}"},
                        {"when":{"status":"output-limit"},"response":"The program exceeded the captured output limit and was terminated. Execution report: {result}"},
                        {"when":{"status":"spawn-error"},"response":"The selected interpreter could not start the program. Execution report: {result}"},
                        {"when":{"status":"syntax-error"},"response":"The generated source failed syntax validation and was not executed. Execution report: {result}"},
                        {"when":{"status":"failed"},"response":"Pre-execution inspection failed; the program was not approved to run. Execution report: {result}"},
                        {"when":{"status":"invalid-report"},"response":"Pre-execution inspection returned an invalid report; the program was not approved to run. Execution report: {result}"},
                        {"when":{"status":"cancelled"},"response":"Program execution was cancelled. Execution report: {result}"},
                        {"when":{"status":"saved-not-run"},"response":"The program was saved, but execution was not approved. Execution report: {result}"},
                        {"when":{"status":"exited","exitCodeText":"0","acceptanceAssessment":"passed"},"response":"The explicitly requested stdout criterion passed. This does not verify broader application behavior. Execution report: {result}"},
                        {"when":{"status":"exited","exitCodeText":"0","acceptanceAssessment":"failed"},"response":"The process ran, but its stdout did not match the explicitly requested value. Execution report: {result}"}
                      ]
                    },
                    {
                      "pattern": "run {subject:text} in javascript",
                      "arguments": { "subject": "$subject", "language": "javascript" },
                      "response": "Execution report: {result}",
                      "responseCases": [
                        {"when":{"status":"exited","exitCodeText":"0"},"response":"Program execution succeeded. This does not verify broader application behavior. Execution report: {result}"},
                        {"when":{"status":"exited"},"response":"The program process exited with a non-zero or unavailable exit code. Execution report: {result}"},
                        {"when":{"status":"timed-out"},"response":"The program exceeded the execution time limit and was terminated. Execution report: {result}"},
                        {"when":{"status":"output-limit"},"response":"The program exceeded the captured output limit and was terminated. Execution report: {result}"},
                        {"when":{"status":"spawn-error"},"response":"The selected interpreter could not start the program. Execution report: {result}"},
                        {"when":{"status":"syntax-error"},"response":"The generated source failed syntax validation and was not executed. Execution report: {result}"},
                        {"when":{"status":"failed"},"response":"Pre-execution inspection failed; the program was not approved to run. Execution report: {result}"},
                        {"when":{"status":"invalid-report"},"response":"Pre-execution inspection returned an invalid report; the program was not approved to run. Execution report: {result}"},
                        {"when":{"status":"cancelled"},"response":"Program execution was cancelled. Execution report: {result}"},
                        {"when":{"status":"saved-not-run"},"response":"The program was saved, but execution was not approved. Execution report: {result}"},
                        {"when":{"status":"exited","exitCodeText":"0","acceptanceAssessment":"passed"},"response":"The explicitly requested stdout criterion passed. This does not verify broader application behavior. Execution report: {result}"},
                        {"when":{"status":"exited","exitCodeText":"0","acceptanceAssessment":"failed"},"response":"The process ran, but its stdout did not match the explicitly requested value. Execution report: {result}"}
                      ]
                    },
                    {
                      "pattern": "run {subject:text} in python and verify stdout equals {expectedOutput:text}",
                      "arguments": { "subject": "$subject", "language": "python", "expectedOutput": "$expectedOutput" },
                      "response": "Execution report: {result}",
                      "responseCases": [
                        {"when":{"status":"exited","exitCodeText":"0"},"response":"Program execution succeeded. This does not verify broader application behavior. Execution report: {result}"},
                        {"when":{"status":"exited"},"response":"The program process exited with a non-zero or unavailable exit code. Execution report: {result}"},
                        {"when":{"status":"timed-out"},"response":"The program exceeded the execution time limit and was terminated. Execution report: {result}"},
                        {"when":{"status":"output-limit"},"response":"The program exceeded the captured output limit and was terminated. Execution report: {result}"},
                        {"when":{"status":"spawn-error"},"response":"The selected interpreter could not start the program. Execution report: {result}"},
                        {"when":{"status":"syntax-error"},"response":"The generated source failed syntax validation and was not executed. Execution report: {result}"},
                        {"when":{"status":"failed"},"response":"Pre-execution inspection failed; the program was not approved to run. Execution report: {result}"},
                        {"when":{"status":"invalid-report"},"response":"Pre-execution inspection returned an invalid report; the program was not approved to run. Execution report: {result}"},
                        {"when":{"status":"cancelled"},"response":"Program execution was cancelled. Execution report: {result}"},
                        {"when":{"status":"saved-not-run"},"response":"The program was saved, but execution was not approved. Execution report: {result}"},
                        {"when":{"status":"exited","exitCodeText":"0","acceptanceAssessment":"passed"},"response":"The explicitly requested stdout criterion passed. This does not verify broader application behavior. Execution report: {result}"},
                        {"when":{"status":"exited","exitCodeText":"0","acceptanceAssessment":"failed"},"response":"The process ran, but its stdout did not match the explicitly requested value. Execution report: {result}"}
                      ]
                    },
                    {
                      "pattern": "run {subject:text} in javascript and verify stdout equals {expectedOutput:text}",
                      "arguments": { "subject": "$subject", "language": "javascript", "expectedOutput": "$expectedOutput" },
                      "response": "Execution report: {result}",
                      "responseCases": [
                        {"when":{"status":"exited","exitCodeText":"0"},"response":"Program execution succeeded. This does not verify broader application behavior. Execution report: {result}"},
                        {"when":{"status":"exited"},"response":"The program process exited with a non-zero or unavailable exit code. Execution report: {result}"},
                        {"when":{"status":"timed-out"},"response":"The program exceeded the execution time limit and was terminated. Execution report: {result}"},
                        {"when":{"status":"output-limit"},"response":"The program exceeded the captured output limit and was terminated. Execution report: {result}"},
                        {"when":{"status":"spawn-error"},"response":"The selected interpreter could not start the program. Execution report: {result}"},
                        {"when":{"status":"syntax-error"},"response":"The generated source failed syntax validation and was not executed. Execution report: {result}"},
                        {"when":{"status":"failed"},"response":"Pre-execution inspection failed; the program was not approved to run. Execution report: {result}"},
                        {"when":{"status":"invalid-report"},"response":"Pre-execution inspection returned an invalid report; the program was not approved to run. Execution report: {result}"},
                        {"when":{"status":"cancelled"},"response":"Program execution was cancelled. Execution report: {result}"},
                        {"when":{"status":"saved-not-run"},"response":"The program was saved, but execution was not approved. Execution report: {result}"},
                        {"when":{"status":"exited","exitCodeText":"0","acceptanceAssessment":"passed"},"response":"The explicitly requested stdout criterion passed. This does not verify broader application behavior. Execution report: {result}"},
                        {"when":{"status":"exited","exitCodeText":"0","acceptanceAssessment":"failed"},"response":"The process ran, but its stdout did not match the explicitly requested value. Execution report: {result}"}
                      ]
                    }
                  ]
                }
                """);

            File.WriteAllText(
                System.IO.Path.Combine(toolPath.FullName, "main.py"),
                "raise SystemExit(99)  # The server must never execute this client-only tool.");
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
    }

    private sealed class TemporaryToolDirectory : IDisposable
    {
        public TemporaryToolDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"lattice-server-tools-{Guid.NewGuid():N}");
            var toolPath = Directory.CreateDirectory(System.IO.Path.Combine(Path, "echo"));

            File.WriteAllText(
                System.IO.Path.Combine(toolPath.FullName, "tool.json"),
                """
                {
                  "protocolVersion": 1,
                  "id": "echo",
                  "name": "Echo",
                  "description": "Returns the supplied message.",
                  "command": "python",
                  "arguments": ["main.py"],
                  "inputs": [
                    {
                      "name": "message",
                      "description": "The message to echo.",
                      "type": "string",
                      "required": true
                    }
                  ],
                  "permissions": [],
                  "intents": [
                    {
                      "pattern": "echo {message:text}",
                      "arguments": {
                        "message": "$message"
                      },
                      "response": "Echoed: {result}"
                    }
                  ]
                }
                """);

            File.WriteAllText(
                System.IO.Path.Combine(toolPath.FullName, "main.py"),
                "print('not invoked by this test')");
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
    }

}
