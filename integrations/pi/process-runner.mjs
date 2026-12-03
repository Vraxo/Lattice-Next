import { spawn } from "node:child_process";

const DEFAULT_TIMEOUT_MS = 120_000;
const DEFAULT_OUTPUT_LIMIT_BYTES = 2_048;
const DEFAULT_SYNTAX_TIMEOUT_MS = 10_000;
const PYTHON_SYNTAX_CHECK_SCRIPT =
  "import ast, pathlib, sys; ast.parse(pathlib.Path(sys.argv[1]).read_text(encoding='utf-8'), filename=sys.argv[1])";
const PYTHON_IMPORT_CHECK_SCRIPT =
  "import ast, importlib.util, json, pathlib, sys; " +
  "tree = ast.parse(pathlib.Path(sys.argv[1]).read_text(encoding='utf-8'), filename=sys.argv[1]); " +
  "names = ({alias.name.split('.')[0] for node in ast.walk(tree) if isinstance(node, ast.Import) for alias in node.names} | " +
  "{node.module.split('.')[0] for node in ast.walk(tree) if isinstance(node, ast.ImportFrom) and node.level == 0 and node.module}) - {'__future__'}; " +
  "unresolved = sorted(name for name in names if importlib.util.find_spec(name) is None); " +
  "print(json.dumps({'imports': sorted(names), 'unresolvedImports': unresolved}))";
const JAVASCRIPT_IMPORT_CHECK_SCRIPT = "const fs = require(\"node:fs\");\nconst path = require(\"node:path\");\nconst { createRequire, builtinModules } = require(\"node:module\");\nconst targetPath = path.resolve(process.argv[1]);\nconst source = fs.readFileSync(targetPath, \"utf8\");\nconst patterns = [\n  /\\bimport\\s+(?:[^'\";]*?\\s+from\\s*)?[\"']([^\"']+)[\"']/g,\n  /\\bexport\\s+[^'\";]*?\\s+from\\s*[\"']([^\"']+)[\"']/g,\n  /\\brequire\\s*\\(\\s*[\"']([^\"']+)[\"']\\s*\\)/g,\n];\nconst imports = new Set();\nfor (const pattern of patterns) {\n  for (const match of source.matchAll(pattern)) imports.add(match[1]);\n}\nconst builtins = new Set(builtinModules.flatMap((name) => [name, \"node:\" + name]));\nconst resolveFromProgram = createRequire(targetPath);\nconst unresolvedImports = [...imports].filter((specifier) => {\n  if (builtins.has(specifier)) return false;\n  try {\n    resolveFromProgram.resolve(specifier);\n    return false;\n  } catch {\n    return true;\n  }\n}).sort();\nprocess.stdout.write(JSON.stringify({\n  imports: [...imports].sort(),\n  unresolvedImports,\n}));";

export function getProgramInterpreter(language) {
  const normalized = language.trim().toLowerCase();
  if (normalized === "python") return "python";
  if (normalized === "javascript") return "node";
  throw new Error("This integration currently runs Python and JavaScript programs only.");
}

export function evaluateProgramTaskOutcome(report) {
  if (report === null || typeof report !== "object") {
    return {
      processOutcome: "unknown",
      goalAssessment: "unverified",
      nextAction: "inspect-process-report",
      outcomeExplanation: "No structured process report was available; the requested goal cannot be assessed.",
    };
  }

  switch (report.status) {
    case "saved-not-run":
      return {
        processOutcome: "not-run",
        goalAssessment: "not-assessed",
        nextAction: "await-user-direction",
        outcomeExplanation: "The program was saved, but execution was not approved; no process was started.",
      };

    case "cancelled":
      return {
        processOutcome: "cancelled",
        goalAssessment: "unverified",
        nextAction: "await-user-direction",
        outcomeExplanation: "Execution was cancelled before a completion result was available.",
      };

    case "syntax-error":
      return {
        processOutcome: "not-started",
        goalAssessment: "unverified",
        nextAction: "repair-syntax",
        outcomeExplanation: "The selected interpreter could not parse the saved source, so the generated program was not executed.",
      };

    case "spawn-error":
      return {
        processOutcome: "launch-failed",
        goalAssessment: "unverified",
        nextAction: "inspect-launch-error",
        outcomeExplanation: "The selected interpreter could not be started. Inspect the launch error before deciding whether to retry.",
      };

    case "timed-out":
      return {
        processOutcome: "timed-out",
        goalAssessment: "unverified",
        nextAction: "inspect-timeout",
        outcomeExplanation: "Execution exceeded the configured time limit and was terminated.",
      };

    case "output-limit":
      return {
        processOutcome: "output-limited",
        goalAssessment: "unverified",
        nextAction: "inspect-output",
        outcomeExplanation: "Execution exceeded the captured output limit and was terminated; the available output is incomplete.",
      };

    case "failed":
    case "invalid-report":
      return {
        processOutcome: "preflight-failed",
        goalAssessment: "unverified",
        nextAction: "inspect-preflight-report",
        outcomeExplanation: "The import inspection did not produce a usable result, so execution was not approved.",
      };

    case "exited":
      if (Number.isInteger(report.exitCode) && report.exitCode === 0) {
        return {
          processOutcome: "process-succeeded",
          goalAssessment: "unverified",
          nextAction: "verify-application-behavior",
          outcomeExplanation: "The process exited with code 0. This confirms normal process completion only; it does not verify that the requested application behaves as intended.",
        };
      }

      if (Number.isInteger(report.exitCode) && report.exitCode !== 0) {
        return {
          processOutcome: "process-failed",
          goalAssessment: "unverified",
          nextAction: "inspect-process-error",
          outcomeExplanation: `The process exited with code ${report.exitCode}. Inspect stderr before deciding whether to repair and rerun.`,
        };
      }

      break;
  }

  return {
    processOutcome: "unknown",
    goalAssessment: "unverified",
    nextAction: "inspect-process-report",
    outcomeExplanation: "The process report has no recognized completion result; no claim about the requested goal is made.",
  };
}

export function evaluateProgramOutputAcceptance(report, expectedOutput) {
  if (typeof expectedOutput !== "string") {
    return {
      acceptanceAssessment: "not-requested",
      acceptanceCheck: null,
    };
  }

  const actualOutput = typeof report?.stdout === "string" ? report.stdout : "";
  const isQuoted =
    expectedOutput.length >= 2 &&
    ((expectedOutput.startsWith('"') && expectedOutput.endsWith('"')) ||
      (expectedOutput.startsWith("'") && expectedOutput.endsWith("'")));
  const comparisonOutput = isQuoted
    ? expectedOutput.slice(1, -1)
    : expectedOutput;
  const check = {
    criterion: "stdout-equals",
    expectedOutput: comparisonOutput,
    actualOutput,
    passed: false,
    ...(isQuoted ? { expectedOutputWasQuoted: true } : {}),
  };

  if (report?.status !== "exited" || report.exitCode !== 0) {
    return {
      acceptanceAssessment: "not-evaluated",
      acceptanceCheck: {
        ...check,
        reason: "The process did not exit successfully.",
      },
    };
  }

  if (report.stdoutTruncated === true) {
    return {
      acceptanceAssessment: "not-evaluated",
      acceptanceCheck: {
        ...check,
        reason: "Standard output was truncated, so the complete criterion cannot be checked.",
      },
    };
  }

  const removeOneTrailingLineEnding = (value) =>
    value.endsWith("\r\n") ? value.slice(0, -2) :
      value.endsWith("\n") || value.endsWith("\r") ? value.slice(0, -1) :
        value;

  const passed =
    removeOneTrailingLineEnding(actualOutput) ===
    removeOneTrailingLineEnding(comparisonOutput);

  return {
    acceptanceAssessment: passed ? "passed" : "failed",
    acceptanceCheck: {
      ...check,
      passed,
      normalization: "One trailing line ending is ignored.",
    },
  };
}

function getProgramEnvironment() {
  const sensitiveName = /(?:API[_-]?KEY|ACCESS[_-]?KEY|(?:^|[_-])KEY(?:$|[_-])|TOKEN|SECRET|PASSWORD|PASSWD|CREDENTIAL|AUTH|COOKIE|SESSION)/i;
  return Object.fromEntries(
    Object.entries(process.env).filter(([name]) => !sensitiveName.test(name)),
  );
}


export function inspectGeneratedProgramImports(targetPath, workspace, language, fileName, signal) {
  const interpreter = getProgramInterpreter(language);
  return new Promise((resolveResult) => {
    const startedAt = Date.now();
    let child, timeout, settled = false, terminationReason = null;
    const stdoutChunks = [], stderrChunks = [];
    let stdoutBytes = 0, stderrBytes = 0;
    const finish = (status, exitCode, childSignal, error = "") => {
      if (settled) return;
      settled = true;
      clearTimeout(timeout);
      signal?.removeEventListener("abort", onAbort);
      const stdout = decodeWithinByteLimit(stdoutChunks, DEFAULT_OUTPUT_LIMIT_BYTES);
      const stderr = decodeWithinByteLimit(stderrChunks, DEFAULT_OUTPUT_LIMIT_BYTES);
      let imports = [], unresolvedImports = [];
      if (status === "checked" && exitCode === 0) {
        try {
          const result = JSON.parse(stdout);
          imports = Array.isArray(result.imports) ? result.imports : [];
          unresolvedImports = Array.isArray(result.unresolvedImports) ? result.unresolvedImports : [];
        } catch { status = "invalid-report"; }
      }
      resolveResult({ status, fileName, language, interpreter, exitCode,
        exitCodeText: exitCode === null ? "unavailable" : String(exitCode),
        signal: childSignal, error, imports, unresolvedImports, stderr,
        stderrTruncated: stderrBytes > DEFAULT_OUTPUT_LIMIT_BYTES,
        durationMs: Date.now() - startedAt });
    };
    const terminate = (reason) => {
      if (terminationReason !== null || settled) return;
      terminationReason = reason;
      terminateProcessTree(child);
    };
    const onAbort = () => terminate("cancelled");
    if (signal?.aborted) { finish("cancelled", null, null); return; }
    try {
      const checkerArguments = language.trim().toLowerCase() === "python"
        ? ["-I", "-c", PYTHON_IMPORT_CHECK_SCRIPT, targetPath]
        : ["-e", JAVASCRIPT_IMPORT_CHECK_SCRIPT, targetPath];
      child = spawn(interpreter, checkerArguments, {
        cwd: workspace, shell: false, windowsHide: true,
        detached: process.platform !== "win32",
        stdio: ["ignore", "pipe", "pipe"], env: getProgramEnvironment(),
      });
    } catch (error) {
      finish("spawn-error", null, null, error instanceof Error ? error.message : "The import checker could not start.");
      return;
    }
    timeout = setTimeout(() => terminate("timed-out"), DEFAULT_SYNTAX_TIMEOUT_MS);
    signal?.addEventListener("abort", onAbort, { once: true });
    const append = (chunks, currentBytes, chunk) => {
      const buffer = Buffer.isBuffer(chunk) ? chunk : Buffer.from(chunk);
      const remaining = Math.max(0, DEFAULT_OUTPUT_LIMIT_BYTES - currentBytes);
      if (remaining > 0) chunks.push(buffer.subarray(0, remaining));
      return currentBytes + buffer.length;
    };
    child.stdout?.on("data", (chunk) => {
      stdoutBytes = append(stdoutChunks, stdoutBytes, chunk);
      if (stdoutBytes > DEFAULT_OUTPUT_LIMIT_BYTES) terminate("output-limit");
    });
    child.stderr?.on("data", (chunk) => {
      stderrBytes = append(stderrChunks, stderrBytes, chunk);
      if (stderrBytes > DEFAULT_OUTPUT_LIMIT_BYTES) terminate("output-limit");
    });
    child.once("error", (error) => finish("spawn-error", null, null, error.message));
    child.once("close", (exitCode, childSignal) =>
      finish(terminationReason ?? (exitCode === 0 ? "checked" : "failed"), exitCode, childSignal));
    if (signal?.aborted) onAbort();
  });
}

export function checkGeneratedProgramSyntax(
  targetPath,
  workspace,
  language,
  fileName,
  signal,
) {
  const interpreter = getProgramInterpreter(language);

  return new Promise((resolveResult) => {
    const startedAt = Date.now();
    let child;
    let timeout;
    let settled = false;
    let terminationReason = null;
    const stderrChunks = [];
    let stderrBytes = 0;
    let stderrTruncated = false;

    const finish = (status, exitCode, childSignal, error = "") => {
      if (settled) return;
      settled = true;
      clearTimeout(timeout);
      signal?.removeEventListener("abort", onAbort);

      resolveResult({
        status,
        fileName,
        language,
        interpreter,
        exitCode,
        exitCodeText: exitCode === null ? "unavailable" : String(exitCode),
        signal: childSignal,
        error,
        stderr: decodeWithinByteLimit(stderrChunks, DEFAULT_OUTPUT_LIMIT_BYTES),
        stderrTruncated,
        durationMs: Date.now() - startedAt,
      });
    };

    const terminate = (reason) => {
      if (terminationReason !== null || settled) return;
      terminationReason = reason;
      terminateProcessTree(child);
    };

    const onAbort = () => terminate("cancelled");

    if (signal?.aborted) {
      finish("cancelled", null, null);
      return;
    }

    try {
      const checkerArguments = language.trim().toLowerCase() === "python"
        ? ["-I", "-c", PYTHON_SYNTAX_CHECK_SCRIPT, targetPath]
        : ["--check", targetPath];
      child = spawn(
        interpreter,
        checkerArguments,
        {
          cwd: workspace,
          shell: false,
          windowsHide: true,
          detached: process.platform !== "win32",
          stdio: ["ignore", "ignore", "pipe"],
          env: getProgramEnvironment(),
        },
      );
    } catch (error) {
      finish(
        "spawn-error",
        null,
        null,
        error instanceof Error ? error.message : "The syntax checker could not start.",
      );
      return;
    }

    timeout = setTimeout(
      () => terminate("timed-out"),
      DEFAULT_SYNTAX_TIMEOUT_MS,
    );
    signal?.addEventListener("abort", onAbort, { once: true });

    child.stderr?.on("data", (chunk) => {
      const buffer = Buffer.isBuffer(chunk) ? chunk : Buffer.from(chunk);
      const remaining = Math.max(0, DEFAULT_OUTPUT_LIMIT_BYTES - stderrBytes);
      const retained = buffer.subarray(0, remaining);

      if (retained.length > 0) stderrChunks.push(retained);
      stderrBytes += retained.length;
      if (buffer.length > remaining) {
        stderrTruncated = true;
        terminate("output-limit");
      }
    });

    child.once("error", (error) => {
      finish("spawn-error", null, null, error.message);
    });
    child.once("close", (exitCode, childSignal) => {
      const status = terminationReason ??
        (exitCode === 0 ? "passed" : "failed");
      finish(status, exitCode, childSignal);
    });

    if (signal?.aborted) onAbort();
  });
}

function decodeWithinByteLimit(chunks, maximumBytes) {
  const decoded = new TextDecoder().decode(Buffer.concat(chunks));
  let content = "";
  let usedBytes = 0;

  for (const character of decoded) {
    const characterBytes = Buffer.byteLength(character, "utf8");

    if (usedBytes + characterBytes > maximumBytes) {
      break;
    }

    content += character;
    usedBytes += characterBytes;
  }

  return content;
}

function terminateProcessTree(child) {
  if (!child?.pid) {
    child?.kill("SIGKILL");
    return;
  }

  if (process.platform === "win32") {
    try {
      const killer = spawn(
        "taskkill",
        ["/PID", String(child.pid), "/T", "/F"],
        { shell: false, windowsHide: true, stdio: "ignore" },
      );
      killer.once("error", () => child.kill("SIGKILL"));
      killer.once("close", (code) => {
        if (code !== 0) child.kill("SIGKILL");
      });
      killer.unref();
    } catch {
      child.kill("SIGKILL");
    }

    return;
  }

  try {
    process.kill(-child.pid, "SIGKILL");
  } catch {
    child.kill("SIGKILL");
  }
}

export function runGeneratedProgram(
  targetPath,
  workspace,
  language,
  fileName,
  signal,
  options = {},
) {
  const interpreter = getProgramInterpreter(language);
  const timeoutMs = options.timeoutMs ?? DEFAULT_TIMEOUT_MS;
  const maxOutputBytes = options.maxOutputBytes ?? DEFAULT_OUTPUT_LIMIT_BYTES;

  if (!Number.isInteger(timeoutMs) || timeoutMs < 1 || timeoutMs > DEFAULT_TIMEOUT_MS) {
    throw new RangeError("The generated-program timeout must be between 1 and 120,000 ms.");
  }

  if (!Number.isInteger(maxOutputBytes) || maxOutputBytes < 1 ||
      maxOutputBytes > DEFAULT_OUTPUT_LIMIT_BYTES) {
    throw new RangeError("The generated-program output limit must be between 1 and 2,048 bytes.");
  }

  return new Promise((resolveResult) => {
    const startedAt = Date.now();
    let child;
    let timeout;
    let settled = false;
    let terminationReason = null;
    const stdoutChunks = [];
    const stderrChunks = [];
    let stdoutBytes = 0;
    let stderrBytes = 0;
    let stdoutTruncated = false;
    let stderrTruncated = false;

    const finish = (status, exitCode, childSignal, error = "") => {
      if (settled) return;
      settled = true;
      clearTimeout(timeout);
      signal?.removeEventListener("abort", onAbort);

      const stdout = decodeWithinByteLimit(stdoutChunks, maxOutputBytes);
      const stderr = decodeWithinByteLimit(stderrChunks, maxOutputBytes);

      resolveResult({
        status,
        fileName,
        language,
        interpreter,
        exitCode,
        exitCodeText: exitCode === null ? "unavailable" : String(exitCode),
        signal: childSignal,
        error,
        stdout,
        stderr,
        stdoutTruncated,
        stderrTruncated,
        durationMs: Date.now() - startedAt,
      });
    };

    const terminate = (reason) => {
      if (terminationReason !== null || settled) return;
      terminationReason = reason;
      terminateProcessTree(child);
    };

    const onAbort = () => terminate("cancelled");

    const appendOutput = (stream, chunk) => {
      const buffer = Buffer.isBuffer(chunk) ? chunk : Buffer.from(chunk);
      const usedBytes = stream === "stdout" ? stdoutBytes : stderrBytes;
      const remaining = Math.max(0, maxOutputBytes - usedBytes);
      const retained = buffer.subarray(0, remaining);

      if (stream === "stdout") {
        if (retained.length > 0) stdoutChunks.push(retained);
        stdoutBytes += retained.length;
        if (buffer.length > remaining) stdoutTruncated = true;
      } else {
        if (retained.length > 0) stderrChunks.push(retained);
        stderrBytes += retained.length;
        if (buffer.length > remaining) stderrTruncated = true;
      }

      if (buffer.length > remaining) {
        terminate("output-limit");
      }
    };

    if (signal?.aborted) {
      finish("cancelled", null, null);
      return;
    }

    try {
      child = spawn(interpreter, [targetPath], {
        cwd: workspace,
        shell: false,
        windowsHide: true,
        detached: process.platform !== "win32",
        stdio: ["ignore", "pipe", "pipe"],
        env: {
          ...getProgramEnvironment(),
          ...(language.trim().toLowerCase() === "python"
            ? { PYGAME_HIDE_SUPPORT_PROMPT: "1" }
            : {}),
        },
      });
    } catch (error) {
      finish(
        "spawn-error",
        null,
        null,
        error instanceof Error ? error.message : "The process could not start.",
      );
      return;
    }

    timeout = setTimeout(() => terminate("timed-out"), timeoutMs);
    signal?.addEventListener("abort", onAbort, { once: true });

    child.stdout?.on("data", (chunk) => appendOutput("stdout", chunk));
    child.stderr?.on("data", (chunk) => appendOutput("stderr", chunk));
    child.once("error", (error) => {
      finish("spawn-error", null, null, error.message);
    });
    child.once("close", (exitCode, childSignal) => {
      finish(terminationReason ?? "exited", exitCode, childSignal);
    });

    if (signal?.aborted) onAbort();
  });
}
