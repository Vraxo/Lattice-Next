import assert from "node:assert/strict";
import test from "node:test";
import { diagnoseDotnetTestFailure } from "./test-diagnostics.mjs";

const WORKSPACE = "/workspace/project";
const FAILED_EXIT = { status: "failed", exitCode: 1, truncated: false };

test("diagnoses one failed test and returns its workspace-relative source location", () => {
  const output = [
    "failed Sample.Tests.ParserTests.Rejects_unknown_selector (2ms)",
    "  Assert.True() Failure",
    "    at Sample.Tests.ParserTests.Rejects_unknown_selector() in /workspace/project/tests/ParserTests.cs:line 42",
  ].join("\n");

  assert.deepEqual(
    diagnoseDotnetTestFailure(output, WORKSPACE, FAILED_EXIT.status, FAILED_EXIT.exitCode, FAILED_EXIT.truncated),
    {
      tool: "dotnet-test-diagnostics",
      status: "diagnosed",
      failureCount: 1,
      failedTest: "Sample.Tests.ParserTests.Rejects_unknown_selector",
      sourceFile: "tests/ParserTests.cs",
      sourceLine: 42,
    },
  );
});

test("parses native Microsoft Testing Platform stack trace locations", () => {
  const output = [
    "failed Sample.Tests.MathHelperTests.Add_returns_sum (20ms)",
    "  Xunit.MicrosoftTestingPlatform.XunitException: System.InvalidOperationException : not implemented",
    "    at Sample.MathHelper.Add(Int32 left, Int32 right) in /workspace/project/src/MathHelper.cs:7",
    "    at Sample.Tests.MathHelperTests.Add_returns_sum() in /workspace/project/Tests.cs:11",
  ].join("\n");

  const result = diagnoseDotnetTestFailure(
    output,
    WORKSPACE,
    FAILED_EXIT.status,
    FAILED_EXIT.exitCode,
    FAILED_EXIT.truncated,
  );

  assert.equal(result.status, "diagnosed");
  assert.equal(result.failedTest, "Sample.Tests.MathHelperTests.Add_returns_sum");
  assert.equal(result.sourceFile, "src/MathHelper.cs");
  assert.equal(result.sourceLine, 7);
});

test("does not return source paths outside the workspace", () => {
  const output = [
    "failed Sample.Tests.ParserTests.Rejects_unknown_selector (2ms)",
    "  at Sample.Tests.ParserTests.Rejects_unknown_selector() in /other/repo/tests/ParserTests.cs:line 42",
  ].join("\n");

  const result = diagnoseDotnetTestFailure(
    output,
    WORKSPACE,
    FAILED_EXIT.status,
    FAILED_EXIT.exitCode,
    FAILED_EXIT.truncated,
  );

  assert.equal(result.status, "source-not-found");
  assert.equal(result.sourceFile, null);
  assert.equal(result.sourceLine, null);
});

test("does not select one failure when multiple tests failed", () => {
  const output = [
    "failed Sample.Tests.First (1ms)",
    "  at Sample.Tests.First() in /workspace/project/tests/First.cs:line 10",
    "failed Sample.Tests.Second (1ms)",
    "  at Sample.Tests.Second() in /workspace/project/tests/Second.cs:line 20",
  ].join("\n");

  const result = diagnoseDotnetTestFailure(
    output,
    WORKSPACE,
    FAILED_EXIT.status,
    FAILED_EXIT.exitCode,
    FAILED_EXIT.truncated,
  );

  assert.equal(result.status, "ambiguous");
  assert.equal(result.failureCount, 2);
  assert.equal(result.sourceFile, null);
});

test("ignores output without a failed-test record", () => {
  const result = diagnoseDotnetTestFailure(
    "Passed 2189 tests.",
    WORKSPACE,
    FAILED_EXIT.status,
    FAILED_EXIT.exitCode,
    FAILED_EXIT.truncated,
  );

  assert.equal(result.status, "no-failures");
  assert.equal(result.failureCount, 0);
});

test("does not inspect output from a successful process", () => {
  const output = [
    "failed Sample.Tests.ParserTests.Rejects_unknown_selector (2ms)",
    "  at Sample.Tests.ParserTests.Rejects_unknown_selector() in /workspace/project/tests/ParserTests.cs:line 42",
  ].join("\n");

  const result = diagnoseDotnetTestFailure(output, WORKSPACE, "completed", 0, false);

  assert.equal(result.status, "not-failed");
  assert.equal(result.sourceFile, null);
});

test("does not diagnose truncated failure output", () => {
  const output = [
    "failed Sample.Tests.ParserTests.Rejects_unknown_selector (2ms)",
    "  at Sample.Tests.ParserTests.Rejects_unknown_selector() in /workspace/project/tests/ParserTests.cs:line 42",
  ].join("\n");

  const result = diagnoseDotnetTestFailure(output, WORKSPACE, "failed", 1, true);

  assert.equal(result.status, "output-truncated");
  assert.equal(result.sourceFile, null);
});

test("rejects oversized or invalid diagnostic input", () => {
  assert.equal(
    diagnoseDotnetTestFailure(
      "x".repeat(20 * 1024 + 1),
      WORKSPACE,
      FAILED_EXIT.status,
      FAILED_EXIT.exitCode,
      FAILED_EXIT.truncated,
    ).status,
    "invalid-output",
  );
  assert.equal(
    diagnoseDotnetTestFailure(42, WORKSPACE, FAILED_EXIT.status, FAILED_EXIT.exitCode, false).status,
    "invalid-output",
  );
  assert.equal(
    diagnoseDotnetTestFailure("failed Test (1ms)", WORKSPACE, FAILED_EXIT.status, null, false).status,
    "invalid-output",
  );
});

test("normalizes workspace-relative paths", () => {
  const output = [
    "failed Sample.Tests.ParserTests.Rejects_unknown_selector (2ms)",
    "  at Sample.Tests.ParserTests.Rejects_unknown_selector() in tests/ParserTests.cs:line 42",
  ].join("\n");

  const result = diagnoseDotnetTestFailure(
    output,
    WORKSPACE,
    FAILED_EXIT.status,
    FAILED_EXIT.exitCode,
    FAILED_EXIT.truncated,
  );

  assert.equal(result.sourceFile, "tests/ParserTests.cs");
  assert.equal(result.sourceLine, 42);
});
