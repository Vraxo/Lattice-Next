import assert from "node:assert/strict";
import { join } from "node:path";
import test from "node:test";
import { diagnoseDotnetTestFailure } from "./test-diagnostics.mjs";

test("diagnoses one failing test and returns its workspace-relative source location", () => {
  const workspace = "/workspace/project";
  const output = [
    "failed Sample.Tests.ParserTests.Rejects_unknown_selector (2ms)",
    "  Assert.True() Failure",
    "    at Sample.Tests.ParserTests.Rejects_unknown_selector() in /workspace/project/tests/ParserTests.cs:line 42",
  ].join("\n");

  assert.deepEqual(diagnoseDotnetTestFailure(output, workspace), {
    tool: "dotnet-test-diagnostics",
    status: "diagnosed",
    failureCount: 1,
    failedTest: "Sample.Tests.ParserTests.Rejects_unknown_selector",
    sourceFile: "tests/ParserTests.cs",
    sourceLine: 42,
  });
});

test("does not return source paths outside the workspace", () => {
  const output = [
    "Failed Sample.Tests.ParserTests.Rejects_unknown_selector (2ms)",
    "  at Sample.Tests.ParserTests.Rejects_unknown_selector() in /other/repo/tests/ParserTests.cs:line 42",
  ].join("\n");

  const result = diagnoseDotnetTestFailure(output, "/workspace/project");

  assert.equal(result.status, "source-not-found");
  assert.equal(result.sourceFile, null);
  assert.equal(result.sourceLine, null);
});

test("does not select one failure when multiple tests failed", () => {
  const output = [
    "Failed Sample.Tests.First (1ms)",
    "  at Sample.Tests.First() in /workspace/project/tests/First.cs:line 10",
    "Failed Sample.Tests.Second (1ms)",
    "  at Sample.Tests.Second() in /workspace/project/tests/Second.cs:line 20",
  ].join("\n");

  const result = diagnoseDotnetTestFailure(output, "/workspace/project");

  assert.equal(result.status, "ambiguous");
  assert.equal(result.failureCount, 2);
  assert.equal(result.sourceFile, null);
});

test("ignores output without a failed-test record", () => {
  const result = diagnoseDotnetTestFailure("Passed 2189 tests.", "/workspace/project");

  assert.equal(result.status, "no-failures");
  assert.equal(result.failureCount, 0);
});

test("rejects oversized or invalid diagnostic input", () => {
  assert.equal(
    diagnoseDotnetTestFailure("x".repeat(20 * 1024 + 1), "/workspace/project").status,
    "invalid-output",
  );
  assert.equal(
    diagnoseDotnetTestFailure(42, "/workspace/project").status,
    "invalid-output",
  );
});

test("normalizes workspace-relative paths", () => {
  const output = [
    "failed Sample.Tests.ParserTests.Rejects_unknown_selector (2ms)",
    "  at Sample.Tests.ParserTests.Rejects_unknown_selector() in tests/ParserTests.cs:line 42",
  ].join("\n");

  const result = diagnoseDotnetTestFailure(output, "/workspace/project");

  assert.equal(result.sourceFile, "tests/ParserTests.cs");
  assert.equal(result.sourceLine, 42);
});
