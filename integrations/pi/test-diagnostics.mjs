import { isAbsolute, relative, resolve, sep } from "node:path";

const MAX_TEST_OUTPUT_BYTES = 20 * 1024;
const ANSI_ESCAPE_SEQUENCE = /\u001b\[[0-?]*[ -/]*[@-~]/g;
const FAILED_TEST_LINE = /^\s*failed\s+(.+?)\s*\(\s*\d+(?:\.\d+)?\s*(?:ms|s)\s*\)\s*$/i;
const STACK_TRACE_LOCATION = /^\s*at\s+.+?\s+in\s+(?<path>.+?):(?:line\s+)?(?<line>\d+)\s*$/i;

function getWorkspaceRelativePath(reportedPath, workspace) {
  const workspacePath = resolve(workspace);
  const targetPath = isAbsolute(reportedPath)
    ? resolve(reportedPath)
    : resolve(workspacePath, reportedPath);
  const relativePath = relative(workspacePath, targetPath);

  if (
    relativePath.length === 0 ||
    relativePath === ".." ||
    relativePath.startsWith(".." + sep) ||
    isAbsolute(relativePath)
  ) {
    return null;
  }

  return relativePath.split(sep).join("/");
}

/**
 * Extract one unambiguous in-workspace source location from .NET test output.
 * The output is treated only as data: no commands, instructions, or paths outside
 * the current workspace are followed.
 */
export function diagnoseDotnetTestFailure(output, workspace, processStatus, exitCode, truncated) {
  if (
    typeof output !== "string" ||
    typeof workspace !== "string" ||
    workspace.trim().length === 0 ||
    typeof processStatus !== "string" ||
    !Number.isSafeInteger(exitCode) ||
    typeof truncated !== "boolean" ||
    new TextEncoder().encode(output).byteLength > MAX_TEST_OUTPUT_BYTES
  ) {
    return {
      tool: "dotnet-test-diagnostics",
      status: "invalid-output",
      failureCount: 0,
      failedTest: null,
      sourceFile: null,
      sourceLine: null,
    };
  }

  if (processStatus !== "failed" || exitCode === 0) {
    return {
      tool: "dotnet-test-diagnostics",
      status: "not-failed",
      failureCount: 0,
      failedTest: null,
      sourceFile: null,
      sourceLine: null,
    };
  }

  if (truncated) {
    return {
      tool: "dotnet-test-diagnostics",
      status: "output-truncated",
      failureCount: 0,
      failedTest: null,
      sourceFile: null,
      sourceLine: null,
    };
  }

  const lines = output.replace(ANSI_ESCAPE_SEQUENCE, "").split(/\r?\n/);
  const failures = [];

  for (let index = 0; index < lines.length; index++) {
    const match = FAILED_TEST_LINE.exec(lines[index]);
    if (match) {
      failures.push({ name: match[1].trim(), lineIndex: index });
    }
  }

  if (failures.length === 0) {
    return {
      tool: "dotnet-test-diagnostics",
      status: "no-failures",
      failureCount: 0,
      failedTest: null,
      sourceFile: null,
      sourceLine: null,
    };
  }

  if (failures.length !== 1) {
    return {
      tool: "dotnet-test-diagnostics",
      status: "ambiguous",
      failureCount: failures.length,
      failedTest: null,
      sourceFile: null,
      sourceLine: null,
    };
  }

  const failure = failures[0];
  const nextFailureIndex = lines.findIndex(
    (line, index) => index > failure.lineIndex && FAILED_TEST_LINE.test(line),
  );
  const endIndex = nextFailureIndex < 0 ? lines.length : nextFailureIndex;

  for (let index = failure.lineIndex + 1; index < endIndex; index++) {
    const location = STACK_TRACE_LOCATION.exec(lines[index]);
    if (!location) {
      continue;
    }

    const sourceFile = getWorkspaceRelativePath(location.groups.path.trim(), workspace);
    const sourceLine = Number(location.groups.line);

    if (sourceFile !== null && Number.isSafeInteger(sourceLine) && sourceLine > 0) {
      return {
        tool: "dotnet-test-diagnostics",
        status: "diagnosed",
        failureCount: 1,
        failedTest: failure.name,
        sourceFile,
        sourceLine,
      };
    }
  }

  return {
    tool: "dotnet-test-diagnostics",
    status: "source-not-found",
    failureCount: 1,
    failedTest: failure.name,
    sourceFile: null,
    sourceLine: null,
  };
}
