import assert from "node:assert/strict";
import test from "node:test";
import { assessDotnetTestResults, assessPythonUnittestResults } from "./test-results.mjs";

test("assesses a complete passing Microsoft Testing Platform summary", () => {
  const output = [
    "Test run summary: Passed!",
    "  total: 3",
    "  failed: 0",
    "  succeeded: 3",
    "  skipped: 0",
  ].join("\n");

  assert.deepEqual(assessDotnetTestResults(output, "completed", 0, false), {
    tool: "dotnet-test-results",
    status: "passed",
    verificationAssessment: "passed",
    total: 3,
    passed: 3,
    failed: 0,
    skipped: 0,
    summaryFormat: "dotnet-mtp",
    goalAssessment: "unverified",
    explanation: "All 3 reported tests passed. This verifies the reported test suite only; the overall application goal remains unverified.",
  });
});

test("accepts the MTP passed field as an alias for succeeded", () => {
  const output = [
    "Test run summary: Passed!",
    "  total: 2",
    "  failed: 0",
    "  passed: 2",
    "  skipped: 0",
  ].join("\n");

  const result = assessDotnetTestResults(output, "completed", 0, false);
  assert.equal(result.status, "passed");
  assert.equal(result.total, 2);
  assert.equal(result.passed, 2);
});

test("assesses a complete passing VSTest summary", () => {
  const result = assessDotnetTestResults(
    "Passed! - Failed: 0, Passed: 12, Skipped: 0, Total: 12, Duration: 1 s",
    "completed",
    0,
    false,
  );
  assert.equal(result.status, "passed");
  assert.equal(result.total, 12);
  assert.equal(result.passed, 12);
  assert.equal(result.goalAssessment, "unverified");
});

test("reports a failed test criterion even when the process metadata is inconsistent", () => {
  const result = assessDotnetTestResults(
    "Failed! - Failed: 1, Passed: 2, Skipped: 0, Total: 3",
    "failed",
    1,
    false,
  );
  assert.equal(result.status, "failed");
  assert.equal(result.verificationAssessment, "failed");
  assert.equal(result.failed, 1);
});

test("does not claim complete verification when tests were skipped", () => {
  const result = assessDotnetTestResults(
    "Passed! - Failed: 0, Passed: 2, Skipped: 1, Total: 3",
    "completed",
    0,
    false,
  );
  assert.equal(result.status, "passed-with-skips");
  assert.equal(result.verificationAssessment, "partial");
});

test("rejects output without exactly one recognized summary", () => {
  assert.equal(
    assessDotnetTestResults("Build succeeded.", "completed", 0, false).status,
    "summary-not-found",
  );
  assert.equal(
    assessDotnetTestResults(
      "Passed! - Failed: 0, Passed: 1, Skipped: 0, Total: 1\nPassed! - Failed: 0, Passed: 1, Skipped: 0, Total: 1",
      "completed",
      0,
      false,
    ).status,
    "summary-not-found",
  );
});

test("rejects inconsistent summary counts", () => {
  const result = assessDotnetTestResults(
    "Passed! - Failed: 0, Passed: 2, Skipped: 0, Total: 3",
    "completed",
    0,
    false,
  );
  assert.equal(result.status, "invalid-summary");
  assert.equal(result.verificationAssessment, "inconclusive");
});

test("does not accept a passing summary from a failed process", () => {
  const result = assessDotnetTestResults(
    "Passed! - Failed: 0, Passed: 3, Skipped: 0, Total: 3",
    "failed",
    1,
    false,
  );
  assert.equal(result.status, "process-inconsistent");
  assert.equal(result.verificationAssessment, "inconclusive");
});

test("does not assess truncated or oversized output", () => {
  assert.equal(
    assessDotnetTestResults("Passed! - Failed: 0, Passed: 1, Skipped: 0, Total: 1", "completed", 0, true).status,
    "output-truncated",
  );
  assert.equal(
    assessDotnetTestResults("x".repeat(20 * 1024 + 1), "completed", 0, false).status,
    "invalid-output",
  );
});

test("keeps the overall application goal unverified even when the test suite passes", () => {
  const result = assessDotnetTestResults(
    "Passed! - Failed: 0, Passed: 1, Skipped: 0, Total: 1",
    "completed",
    0,
    false,
  );
  assert.equal(result.verificationAssessment, "passed");
  assert.equal(result.goalAssessment, "unverified");
});


import { assessPythonUnittestResults } from "./test-results.mjs";

test("assesses a complete passing Python unittest summary", () => {
  const result = assessPythonUnittestResults(
    "Ran 4 tests in 0.002s\n\nOK",
    "completed",
    0,
    false,
  );
  assert.equal(result.tool, "python-unittest-results");
  assert.equal(result.status, "passed");
  assert.equal(result.verificationAssessment, "passed");
  assert.equal(result.total, 4);
  assert.equal(result.passed, 4);
  assert.equal(result.failed, 0);
  assert.equal(result.summaryFormat, "python-unittest");
  assert.equal(result.goalAssessment, "unverified");
});

test("assesses Python unittest failures and errors", () => {
  const result = assessPythonUnittestResults(
    "Ran 5 tests in 0.003s\n\nFAILED (failures=1, errors=1)",
    "failed",
    1,
    false,
  );
  assert.equal(result.status, "failed");
  assert.equal(result.failed, 2);
  assert.equal(result.verificationAssessment, "failed");
});

test("treats skipped and expected-failure cases as partial evidence", () => {
  const result = assessPythonUnittestResults(
    "Ran 4 tests in 0.002s\n\nOK (skipped=1, expected failures=1)",
    "completed",
    0,
    false,
  );
  assert.equal(result.status, "passed-with-exceptions");
  assert.equal(result.passed, 2);
  assert.equal(result.skipped, 1);
  assert.equal(result.expectedFailures, 1);
  assert.equal(result.verificationAssessment, "partial");
});

test("rejects ambiguous, malformed, inconsistent, truncated, and oversized Python summaries", () => {
  assert.equal(
    assessPythonUnittestResults("Ran 1 test in 0.001s\nOK\nRan 1 test in 0.001s\nOK", "completed", 0, false).status,
    "summary-not-found",
  );
  assert.equal(
    assessPythonUnittestResults("Ran 2 tests in 0.001s\n\nFAILED", "failed", 1, false).status,
    "invalid-summary",
  );
  assert.equal(
    assessPythonUnittestResults("Ran 1 test in 0.001s\n\nOK (skipped=2)", "completed", 0, false).status,
    "invalid-summary",
  );
  assert.equal(
    assessPythonUnittestResults("Ran 1 test in 0.001s\n\nOK", "completed", 0, true).status,
    "output-truncated",
  );
  assert.equal(
    assessPythonUnittestResults("x".repeat(20 * 1024 + 1), "completed", 0, false).status,
    "invalid-output",
  );
});

test("does not accept an OK summary from a failed Python process", () => {
  const result = assessPythonUnittestResults(
    "Ran 2 tests in 0.001s\n\nOK",
    "failed",
    1,
    false,
  );
  assert.equal(result.status, "process-inconsistent");
  assert.equal(result.verificationAssessment, "inconclusive");
  assert.equal(result.goalAssessment, "unverified");
});
