using System.Net.Http.Json;
using System.Text.Json;
using Lattice.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Xunit;

using Xunit;

namespace Lattice.Server.Tests;

public sealed class OpenAiChatCompletionSessionRunnerTests : OpenAiChatCompletionTestBase
{
    [Fact]
    public async Task Chat_completions_include_semantically_derived_criteria_without_a_lattice_request()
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
                    new { role = "user", content = "Create a Pong game." }
                }
            });

        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);

        using var document = JsonDocument.Parse(body);
        var message = document.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message");
        var assessment = message.GetProperty("acceptance_criteria");

        Assert.Equal("Unverified", assessment.GetProperty("goalStatus").GetString());
        Assert.Equal("NoCompatibleVerifier", assessment.GetProperty("verificationStopReason").GetString());
        var criteria = assessment.GetProperty("criteria").EnumerateArray().ToArray();
        Assert.Equal(11, criteria.Length);
        Assert.All(criteria, criterion =>
        {
            Assert.Equal("Unverified", criterion.GetProperty("status").GetString());
            Assert.True(criterion.GetProperty("isRequired").GetBoolean());
            Assert.Empty(criterion.GetProperty("evidence").EnumerateArray());
        });
        Assert.Equal(11, assessment.GetProperty("outstandingCriteria").GetArrayLength());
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
                                    name = "run_command",
                                    arguments = processArguments
                                }
                            }
                        }
                    },
                    new
                    {
                        role = "tool",
                        tool_call_id = "call_process",
                        name = "run_command",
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
                                    name = "test_results",
                                    arguments = testArguments
                                }
                            }
                        }
                    },
                    new
                    {
                        role = "tool",
                        tool_call_id = "call_test_results",
                        name = "test_results",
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
                            name = "test_results",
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
                            toolId = "test_results",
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
        Assert.Equal("AllRequiredCriteriaSatisfied", assessment.GetProperty("verificationStopReason").GetString());
        Assert.Empty(assessment.GetProperty("outstandingCriteria").EnumerateArray());
        var criterion = Assert.Single(assessment.GetProperty("criteria").EnumerateArray());
        Assert.Equal("tests-pass", criterion.GetProperty("id").GetString());
        Assert.Equal("Satisfied", criterion.GetProperty("status").GetString());
        Assert.Equal(
            "call_test_results",
            criterion.GetProperty("evidence")[0].GetProperty("toolCallId").GetString());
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
        var outstanding = assessment.GetProperty("outstandingCriteria").EnumerateArray().ToArray();
        if (!claimIsAuthorized)
        {
            Assert.Empty(results);
            Assert.Equal("NoCompatibleVerifier", assessment.GetProperty("verificationStopReason").GetString());
            var unsupported = Assert.Single(outstanding);
            Assert.Equal("tests-pass", unsupported.GetProperty("criterionId").GetString());
            Assert.Empty(unsupported.GetProperty("availableVerifiers").EnumerateArray());
            return;
        }

        var result = Assert.Single(results);
        if (expectedCriterionStatus == "Satisfied")
        {
            Assert.Equal("AllRequiredCriteriaSatisfied", assessment.GetProperty("verificationStopReason").GetString());
            Assert.Empty(outstanding);
        }
        else
        {
            var pending = Assert.Single(outstanding);
            Assert.Equal("tests-pass", pending.GetProperty("criterionId").GetString());
            if (expectedCriterionStatus == "Failed")
            {
                Assert.Equal("RequiredCriterionFailed", assessment.GetProperty("verificationStopReason").GetString());
                Assert.Empty(pending.GetProperty("availableVerifiers").EnumerateArray());
            }
            else
            {
                Assert.Equal("VerificationRequired", assessment.GetProperty("verificationStopReason").GetString());
                Assert.Single(pending.GetProperty("availableVerifiers").EnumerateArray());
            }
        }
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
        Assert.Equal("VerificationRequired", assessment.GetProperty("verificationStopReason").GetString());
        var outstanding = Assert.Single(assessment.GetProperty("outstandingCriteria").EnumerateArray());
        Assert.Equal("tests-pass", outstanding.GetProperty("criterionId").GetString());
        Assert.Single(outstanding.GetProperty("availableVerifiers").EnumerateArray());
    }
}
