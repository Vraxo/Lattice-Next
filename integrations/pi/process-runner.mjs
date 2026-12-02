import { spawn } from "node:child_process";

const DEFAULT_TIMEOUT_MS = 120_000;
const DEFAULT_OUTPUT_LIMIT_BYTES = 2_048;

export function getProgramInterpreter(language) {
  if (language.trim().toLowerCase() !== "python") {
    throw new Error("This integration currently runs Python programs only.");
  }

  return "python";
}

function getProgramEnvironment() {
  const sensitiveName = /(?:API[_-]?KEY|ACCESS[_-]?KEY|(?:^|[_-])KEY(?:$|[_-])|TOKEN|SECRET|PASSWORD|PASSWD|CREDENTIAL|AUTH|COOKIE|SESSION)/i;
  return Object.fromEntries(
    Object.entries(process.env).filter(([name]) => !sensitiveName.test(name)),
  );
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
    let stdout = "";
    let stderr = "";
    let stdoutTruncated = false;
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
      const current = stream === "stdout" ? stdout : stderr;
      const usedBytes = Buffer.byteLength(current, "utf8");
      const remaining = Math.max(0, maxOutputBytes - usedBytes);
      const retained = buffer.subarray(0, remaining).toString("utf8");

      if (stream === "stdout") {
        stdout += retained;
        if (buffer.length > remaining) stdoutTruncated = true;
      } else {
        stderr += retained;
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
          PYGAME_HIDE_SUPPORT_PROMPT: "1",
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
