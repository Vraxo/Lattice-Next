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
    const match = /^\s*(total|failed|succeeded|passed|skipped):\s*(\d+)\s*$/i.exec(lines[index]);
    if (match) values[match[1].toLowerCase()] = Number(match[2]);
  }

  if (!["total", "failed", "skipped"].every(key => Number.isSafeInteger(values[key]))) {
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


function invalidPythonResult(status, explanation) {
  return {
    ...invalidResult(status, explanation),
    tool: "python-unittest-results",
  };
}

function readPythonUnittestSummary(output) {
  const lines = output.replace(/\u001b\[[0-?]*[ -/]*[@-~]/g, "").split(/\r?\n/);
  const runSummaries = lines
    .map(line => /^\s*Ran\s+(\d+)\s+tests?\s+in\s+\d+(?:\.\d+)?s\s*$/i.exec(line))
    .filter(Boolean);
  const resultSummaries = lines
    .map(line => /^\s*(OK|FAILED)(?:\s+\((.*)\))?\s*$/i.exec(line))
    .filter(Boolean);

  if (runSummaries.length !== 1 || resultSummaries.length !== 1) return null;

  const values = {
    failures: 0,
    errors: 0,
    skipped: 0,
    "expected failures": 0,
    "unexpected successes": 0,
  };
  const details = resultSummaries[0][2];
  const seen = new Set();

  if (details) {
    for (const part of details.split(/,\s*/)) {
      const match = /^(failures|errors|skipped|expected failures|unexpected successes)=(\d+)$/i.exec(part);
      if (!match) return null;
      const key = match[1].toLowerCase();
      if (seen.has(key)) return null;
      seen.add(key);
      values[key] = Number(match[2]);
    }
  }

  return {
    format: "python-unittest",
    state: resultSummaries[0][1].toUpperCase(),
    total: Number(runSummaries[0][1]),
    failed: values.failures + values.errors + values["unexpected successes"],
    skipped: values.skipped,
    expectedFailures: values["expected failures"],
  };
}

/**
 * Assess a complete Python unittest text report. Skipped and expected-failure
 * tests remain partial evidence; a passing run never proves the whole app.
 */
export function assessPythonUnittestResults(output, processStatus, exitCode, truncated) {
  if (
    typeof output !== "string" ||
    typeof processStatus !== "string" ||
    !Number.isSafeInteger(exitCode) ||
    typeof truncated !== "boolean" ||
    new TextEncoder().encode(output).byteLength > MAX_TEST_OUTPUT_BYTES
  ) {
    return invalidPythonResult("invalid-output", "The test output or process metadata was invalid or oversized.");
  }

  if (truncated) {
    return invalidPythonResult("output-truncated", "The test output was truncated, so the complete Python unittest summary cannot be verified.");
  }

  const summary = readPythonUnittestSummary(output);
  if (summary === null) {
    return invalidPythonResult("summary-not-found", "No single recognized Python unittest summary was present in the complete output.");
  }

  const { total, failed, skipped, expectedFailures, state } = summary;
  if (
    ![total, failed, skipped, expectedFailures].every(Number.isSafeInteger) ||
    total <= 0 ||
    failed < 0 ||
    skipped < 0 ||
    expectedFailures < 0 ||
    failed + skipped + expectedFailures > total ||
    (state === "FAILED" && failed === 0) ||
    (state === "OK" && failed > 0)
  ) {
    return invalidPythonResult("invalid-summary", "The Python unittest summary counts were inconsistent or did not describe at least one test.");
  }

  const passed = total - failed - skipped - expectedFailures;
  const base = {
    tool: "python-unittest-results",
    total,
    passed,
    failed,
    skipped,
    expectedFailures,
    summaryFormat: summary.format,
    goalAssessment: "unverified",
  };

  if (failed > 0) {
    return {
      ...base,
      status: "failed",
      verificationAssessment: "failed",
      explanation: failed + " Python unittest case(s) failed. The test criterion failed; the overall application goal remains unverified.",
    };
  }

  if (processStatus !== "completed" || exitCode !== 0) {
    return {
      ...base,
      status: "process-inconsistent",
      verificationAssessment: "inconclusive",
      explanation: "The Python unittest summary reports no failures, but the process did not complete successfully. The test criterion is inconclusive.",
    };
  }

  if (skipped > 0 || expectedFailures > 0) {
    return {
      ...base,
      status: "passed-with-exceptions",
      verificationAssessment: "partial",
      explanation: "The executed Python unittest cases passed, but " +
        (skipped + expectedFailures) +
        " case(s) were skipped or marked as expected failures. The test criterion is only partially verified.",
    };
  }

  return {
    ...base,
    status: "passed",
    verificationAssessment: "passed",
    explanation: "All " + total + " reported Python unittest cases passed. This verifies the reported test suite only; the overall application goal remains unverified.",
  };
}
