using System.Net.Http.Json;
using System.Text.Json;
using Lattice.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Xunit;


namespace Lattice.Server.Tests;

public abstract class OpenAiChatCompletionTestBase
{
    protected static WebApplication CreateApp(string? toolsDirectory = null) =>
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

    protected static HttpClient CreateAuthorizedClient(WebApplication app)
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


    protected sealed class TemporaryVerifierToolDirectory : IDisposable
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

    protected sealed class TemporaryCalculatorToolDirectory : IDisposable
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

    protected sealed class TemporaryClientGeneratedProgramToolDirectory : IDisposable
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

    protected sealed class TemporaryClientRunGeneratedProgramToolDirectory : IDisposable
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

    protected sealed class TemporaryToolDirectory : IDisposable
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
