import { spawn } from "node:child_process";
import { withFileMutationQueue } from "@earendil-works/pi-coding-agent";
import { Type } from "typebox";
import { open, unlink } from "node:fs/promises";
import { basename, dirname, resolve } from "node:path";

const DEFAULT_SERVER_URL = "http://127.0.0.1:5000";
const MAX_SOURCE_BYTES = 1024 * 1024;
const MAX_PROGRAM_RUNTIME_MS = 120_000;
const MAX_PROGRAM_OUTPUT_BYTES = 2_048;
const SAFE_FILE_NAME = /^[A-Za-z0-9_-]+\.[A-Za-z0-9]+$/;

function getServerConfiguration() {
  const rawUrl = process.env.LATTICE_SERVER_URL?.trim() || DEFAULT_SERVER_URL;
  const url = new URL(rawUrl);

  if (url.protocol !== "http:" && url.protocol !== "https:") {
    throw new Error("LATTICE_SERVER_URL must use HTTP or HTTPS.");
  }

  if (url.pathname !== "/" || url.search.length > 0 || url.hash.length > 0 ||
      url.username.length > 0 || url.password.length > 0) {
    throw new Error("LATTICE_SERVER_URL must be a server origin without credentials, path, query, or fragment.");
  }

  const loopbackHosts = new Set(["localhost", "127.0.0.1", "[::1]", "::1"]);
  if (url.protocol === "http:" && !loopbackHosts.has(url.hostname.toLowerCase())) {
    throw new Error("LATTICE_SERVER_URL must use HTTPS when it is not a loopback address.");
  }

  const apiKey = process.env.LATTICE_SERVER_API_KEY?.trim();
  return {
    baseUrl: url.origin,
    headers: {
      "content-type": "application/json",
      ...(apiKey ? { authorization: "Bearer " + apiKey } : {}),
    },
  };
}

async function requestJson(baseUrl, headers, path, options, signal) {
  const response = await fetch(baseUrl + path, {
    ...options,
    headers: { ...headers, ...(options?.headers ?? {}) },
    signal,
  });

  const text = await response.text();
  let payload = {};

  if (text.length > 0) {
    try {
      payload = JSON.parse(text);
    } catch {
      throw new Error("Lattice server returned invalid JSON (HTTP " + response.status + ").");
    }
  }

  if (!response.ok) {
    const message = payload?.error?.message ?? payload?.title ?? "HTTP " + response.status;
    throw new Error("Lattice server request failed: " + message);
  }

  return payload;
}

async function generateArtifact(subject, language, signal) {
  const { baseUrl, headers } = getServerConfiguration();
  const created = await requestJson(
    baseUrl,
    headers,
    "/api/sessions",
    { method: "POST" },
    signal,
  );

  if (typeof created.sessionId !== "string" || created.sessionId.length === 0) {
    throw new Error("Lattice server did not return a session ID.");
  }

  try {
    const request = "Write " + subject.trim() + " in " + language.trim() + ".";
    const turn = await requestJson(
      baseUrl,
      headers,
      "/api/sessions/" + encodeURIComponent(created.sessionId) + "/turns",
      {
        method: "POST",
        body: JSON.stringify({ input: request }),
      },
      signal,
    );

    const artifacts = Array.isArray(turn.utterances)
      ? turn.utterances
          .map((utterance) => utterance?.generatedArtifact)
          .filter((artifact) => artifact !== null && typeof artifact === "object")
      : [];

    if (artifacts.length !== 1) {
      const detail = turn.utterances
        ?.map((utterance) => utterance?.message)
        .filter((message) => typeof message === "string" && message.length > 0)
        .join("\n");
      throw new Error(
        detail || "Lattice could not produce exactly one supported generated program.",
      );
    }

    return artifacts[0];
  } finally {
    await fetch(baseUrl + "/api/sessions/" + encodeURIComponent(created.sessionId), {
      method: "DELETE",
      headers,
    }).catch(() => undefined);
  }
}

function validateArtifact(artifact, requestedLanguage) {
  if (
    typeof artifact.suggestedFileName !== "string" ||
    !SAFE_FILE_NAME.test(artifact.suggestedFileName) ||
    typeof artifact.language !== "string" ||
    artifact.language.toLowerCase() !== requestedLanguage.trim().toLowerCase() ||
    typeof artifact.content !== "string" ||
    artifact.content.length === 0
  ) {
    throw new Error("Lattice returned an invalid or mismatched generated artifact.");
  }

  const sizeBytes = new TextEncoder().encode(artifact.content).byteLength;
  if (sizeBytes > MAX_SOURCE_BYTES) {
    throw new Error("Generated source exceeds the 1 MiB save limit.");
  }

  return { fileName: artifact.suggestedFileName, sizeBytes };
}

async function writeNewFile(targetPath, content) {
  return withFileMutationQueue(targetPath, async () => {
    // Open exclusively so a file that appears after the approval dialog is never overwritten.
    const handle = await open(targetPath, "wx");

    try {
      await handle.writeFile(content, "utf8");
      await handle.sync();
    } catch (error) {
      await handle.close().catch(() => undefined);
      await unlink(targetPath).catch(() => undefined);
      throw error;
    } finally {
      await handle.close().catch(() => undefined);
    }
  });
}

async function saveGeneratedArtifact(subject, language, signal, ctx) {
  if (!ctx.hasUI) {
    throw new Error("Saving requires interactive approval. Run Pi in TUI or RPC mode and retry.");
  }

  if (signal?.aborted) {
    return { status: "cancelled", fileName: null };
  }

  const artifact = await generateArtifact(subject, language, signal);
  const { fileName, sizeBytes } = validateArtifact(artifact, language);
  const workspace = resolve(ctx.cwd);
  const targetPath = resolve(workspace, fileName);

  if (dirname(targetPath) !== workspace || basename(targetPath) !== fileName) {
    throw new Error("The generated filename is outside the workspace root.");
  }

  const approved = await ctx.ui.confirm(
    "Save generated program?",
    "Save " + fileName + " in " + workspace + "? Existing files are never overwritten.",
  );

  if (!approved || signal?.aborted) {
    return { status: "cancelled", fileName };
  }

  await writeNewFile(targetPath, artifact.content);
  return { status: "saved", artifact, fileName, sizeBytes, workspace, targetPath };
}

function getInterpreter(language) {
  if (language.trim().toLowerCase() !== "python") {
    throw new Error("This integration currently runs Python programs only.");
  }

  return "python";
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

function getProgramEnvironment() {
  const sensitiveName = /(?:API[_-]?KEY|ACCESS[_-]?KEY|(?:^|[_-])KEY(?:$|[_-])|TOKEN|SECRET|PASSWORD|PASSWD|CREDENTIAL|AUTH|COOKIE|SESSION)/i;
  return Object.fromEntries(
    Object.entries(process.env).filter(([name]) => !sensitiveName.test(name)),
  );
}

function runGeneratedProgram(targetPath, workspace, language, fileName, signal) {
  const interpreter = getInterpreter(language);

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
      const remaining = Math.max(0, MAX_PROGRAM_OUTPUT_BYTES - usedBytes);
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
        // Do not pass API keys, access tokens, passwords, or other named secrets to generated code.
        // This is still not an OS sandbox: the program runs with the user's account permissions.
        env: {
          ...getProgramEnvironment(),
          PYGAME_HIDE_SUPPORT_PROMPT: "1",
        },
      });
    } catch (error) {
      finish("spawn-error", null, null, error instanceof Error ? error.message : "The process could not start.");
      return;
    }

    timeout = setTimeout(() => terminate("timed-out"), MAX_PROGRAM_RUNTIME_MS);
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

function executionResult(report) {
  const isFailure =
    report.status === "spawn-error" ||
    report.status === "timed-out" ||
    report.status === "output-limit" ||
    (report.status === "exited" && report.exitCode !== 0);
  return {
    content: [{ type: "text", text: JSON.stringify(report) }],
    details: report,
    isError: isFailure,
  };
}

function errorResult(message, details = {}) {
  return {
    content: [{ type: "text", text: message }],
    details: { status: "error", ...details },
    isError: true,
  };
}

export default function latticeWorkspaceExtension(pi) {
  pi.registerTool({
    name: "lattice_save_generated_program",
    label: "Save Generated Program",
    description:
      "Ask Lattice to generate a supported Python program and save its exact source as a new file in the current Pi workspace. Requires interactive user approval. Uses only Lattice's suggested filename, saves in the workspace root, and never overwrites an existing file.",
    promptSnippet: "Generate supported source with Lattice and save it after user approval.",
    promptGuidelines: [
      "Use lattice_save_generated_program only when the user asks to save a generated Python program as a file.",
      "lattice_save_generated_program supports only Python generation requests for which Lattice has structured knowledge. It asks for approval before writing and refuses to overwrite an existing file.",
    ],
    parameters: Type.Object({
      subject: Type.String({ description: "What program or artifact to generate, for example Pong." }),
      language: Type.String({ description: "Target programming language, Python." }),
    }),
    annotations: {
      readOnlyHint: false,
      destructiveHint: true,
      openWorldHint: false,
    },
    async execute(_toolCallId, params, signal, _onUpdate, ctx) {
      try {
        const saved = await saveGeneratedArtifact(params.subject, params.language, signal, ctx);

        if (saved.status !== "saved") {
          return {
            content: [{ type: "text", text: "Save cancelled; no file was written." }],
            details: { status: "cancelled", fileName: saved.fileName },
          };
        }

        return {
          content: [{ type: "text", text: "Saved " + saved.fileName }],
          details: {
            status: "saved",
            fileName: saved.fileName,
            language: saved.artifact.language,
            sizeBytes: saved.sizeBytes,
          },
        };
      } catch (error) {
        const message = error instanceof Error ? error.message : "The generated program could not be saved.";
        return errorResult(message);
      }
    },
  });

  pi.registerTool({
    name: "lattice_run_generated_program",
    label: "Generate, Save, and Run Program",
    description:
      "Ask Lattice to generate a supported Python program, save it as a new workspace file after approval, then run it after a separate approval. Execution uses the current user's permissions and is not sandboxed.",
    promptSnippet: "Generate a supported program with Lattice, save it, and run it only after separate confirmation.",
    promptGuidelines: [
      "Use lattice_run_generated_program only when the user explicitly asks to run a newly generated Python program.",
      "lattice_run_generated_program always asks separately before saving and before executing. Generated code runs with the current user's OS permissions; it is not sandboxed.",
    ],
    parameters: Type.Object({
      subject: Type.String({ description: "What program to generate and run, for example Pong." }),
      language: Type.String({ description: "Supported language: Python." }),
    }),
    annotations: {
      readOnlyHint: false,
      destructiveHint: true,
      openWorldHint: false,
    },
    async execute(_toolCallId, params, signal, _onUpdate, ctx) {
      try {
        const saved = await saveGeneratedArtifact(params.subject, params.language, signal, ctx);

        if (saved.status !== "saved") {
          return {
            content: [{ type: "text", text: "Save cancelled; the program was not run." }],
            details: { status: "cancelled", fileName: saved.fileName },
          };
        }

        const interpreter = getInterpreter(saved.artifact.language);
        const runApproved = await ctx.ui.confirm(
          "Run generated program?",
          "Run " + saved.fileName + " with " + interpreter + " for up to 120 seconds? It will execute with your current user permissions and may access local files or the network. This is not a sandbox.",
        );

        if (!runApproved || signal?.aborted) {
          return executionResult({
            status: "saved-not-run",
            fileName: saved.fileName,
            language: saved.artifact.language,
            interpreter,
            exitCode: null,
            exitCodeText: "not-run",
            signal: null,
            error: "",
            stdout: "",
            stderr: "",
            stdoutTruncated: false,
            stderrTruncated: false,
            durationMs: 0,
          });
        }

        // Keep the source file in Pi's per-file mutation queue for the entire execution window,
        // so another Pi tool cannot edit or replace it while the interpreter is reading it.
        const report = await withFileMutationQueue(saved.targetPath, () =>
          runGeneratedProgram(
            saved.targetPath,
            saved.workspace,
            saved.artifact.language,
            saved.fileName,
            signal,
          ),
        );

        return executionResult(report);
      } catch (error) {
        const message = error instanceof Error ? error.message : "The generated program could not be run.";
        return errorResult(message);
      }
    },
  });
}
