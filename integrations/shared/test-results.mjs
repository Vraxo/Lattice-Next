const MAX_TEST_OUTPUT_BYTES = 20 * 1024;

const SUMMARY_PATTERNS = [
  {
    format: "dotnet-vstest",
    pattern: /^\s*(?:Passed|Failed)!?\s*-\s*Failed:\s*(\d+)\s*,\s*Passed:\s*(\d+)\s*,\s*Skipped:\s*(\d+)\s*,\s*Total:\s*(\d+)\b.*$/i,
  },
  {
    format: "dotnet-test-run",
    pattern: /^\s*Test Run (?:Successful|Failed)\.?\s*Total tests:\s*(\d+)\s*,\s*Passed:\s*(\d+)\s*,\s*Failed:\s*(\d+)\s*,\s*Skipped:\s*(\d+)\s*$/i,
    reorder: true,
  },
];

function invalidResult(status, explanation) {
  return {
    tool: "dotnet-test-results",
    status,
    verificationAssessment: "inconclusive",
    total: null,
    passed: null,
    failed: null,
    skipped: null,
    summaryFormat: null,
    goalAssessment: "unverified",
    explanation,
  };
}

function readMtpSummary(lines) {
  const headers = [];
  for (let index = 0; index < lines.length; index++) {
    if (/^\s*Test run summary:\s*(?:Passed|Failed)!?\s*$/i.test(lines[index])) {
      headers.push(index);
    }
  }

  if (headers.length !== 1) return null;

  const values = {};
  for (let index = headers[0] + 1; index < Math.min(lines.length, headers[0] + 8); index++) {
    const match = /^\s*(total|failed|succeeded|skipped):\s*(\d+)\s*$/i.exec(lines[index]);
    if (match) values[match[1].toLowerCase()] = Number(match[2]);
  }

  if (!["total", "failed", "succeeded", "skipped"].every(key => Number.isSafeInteger(values[key]))) {
    return null;
  }

  const passed = values.succeeded ?? values.passed;
  if (!Number.isSafeInteger(passed) ||
      (values.succeeded !== undefined && values.passed !== undefined && values.succeeded !== values.passed)) {
    return null;
  }

  return {
    format: "dotnet-mtp",
    total: values.total,
    failed: values.failed,
    passed,
    skipped: values.skipped,
  };
}

function readSummary(output) {
  const lines = output.replace(/\u001b\[[0-?]*[ -/]*[@-~]/g, "").split(/\r?\n/);
  const matches = [];

  for (const line of lines) {
    for (const candidate of SUMMARY_PATTERNS) {
      const match = candidate.pattern.exec(line);
      if (!match) continue;
      const numbers = match.slice(1).map(Number);
      matches.push(candidate.reorder
        ? { format: candidate.format, total: numbers[0], passed: numbers[1], failed: numbers[2], skipped: numbers[3] }
        : { format: candidate.format, failed: numbers[0], passed: numbers[1], skipped: numbers[2], total: numbers[3] });
    }
  }

  const mtp = readMtpSummary(lines);
  if (mtp !== null) matches.push(mtp);
  return matches.length === 1 ? matches[0] : null;
}

/**
 * Assess a bounded .NET test-run report. A passing test run is evidence for the
 * tests that ran; it never proves the whole application goal by itself.
 */
export function assessDotnetTestResults(output, processStatus, exitCode, truncated) {
  if (
    typeof output !== "string" ||
    typeof processStatus !== "string" ||
    !Number.isSafeInteger(exitCode) ||
    typeof truncated !== "boolean" ||
    new TextEncoder().encode(output).byteLength > MAX_TEST_OUTPUT_BYTES
  ) {
    return invalidResult("invalid-output", "The test output or process metadata was invalid or oversized.");
  }

  if (truncated) {
    return invalidResult("output-truncated", "The test output was truncated, so the complete test summary cannot be verified.");
  }

  const summary = readSummary(output);
  if (summary === null) {
    return invalidResult("summary-not-found", "No single recognized .NET test summary was present in the complete output.");
  }

  const { total, passed, failed, skipped } = summary;
  if (
    ![total, passed, failed, skipped].every(Number.isSafeInteger) ||
    total <= 0 ||
    passed < 0 ||
    failed < 0 ||
    skipped < 0 ||
    passed + failed + skipped !== total
  ) {
    return invalidResult("invalid-summary", "The test summary counts were inconsistent or did not describe at least one test.");
  }

  const base = {
    tool: "dotnet-test-results",
    total,
    passed,
    failed,
    skipped,
    summaryFormat: summary.format,
    goalAssessment: "unverified",
  };

  if (failed > 0) {
    return {
      ...base,
      status: "failed",
      verificationAssessment: "failed",
      explanation: failed + " test(s) failed. The test criterion failed; the overall application goal remains unverified.",
    };
  }

  if (processStatus !== "completed" || exitCode !== 0) {
    return {
      ...base,
      status: "process-inconsistent",
      verificationAssessment: "inconclusive",
      explanation: "The summary reports no failed tests, but the process did not complete successfully. The test criterion is inconclusive.",
    };
  }

  if (skipped > 0) {
    return {
      ...base,
      status: "passed-with-skips",
      verificationAssessment: "partial",
      explanation: "All executed tests passed, but " + skipped + " test(s) were skipped. The test criterion is only partially verified.",
    };
  }

  return {
    ...base,
    status: "passed",
    verificationAssessment: "passed",
    explanation: "All " + total + " reported tests passed. This verifies the reported test suite only; the overall application goal remains unverified.",
  };
}
