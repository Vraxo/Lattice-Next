import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { createServer } from "node:net";
import {
  copyFile,
  mkdir,
  mkdtemp,
  readFile,
  readdir,
  rm,
  writeFile,
} from "node:fs/promises";
import { tmpdir } from "node:os";
import { resolve, join } from "node:path";
import { fileURLToPath } from "node:url";
import test from "node:test";

const REPOSITORY_ROOT = resolve(fileURLToPath(new URL("../..", import.meta.url)));
const PI_EXECUTABLE = resolve(REPOSITORY_ROOT, "node_modules", ".bin", "pi");
const PI_EXTENSION = resolve(REPOSITORY_ROOT, "integrations/pi/lattice-workspace.js");
const SAVE_TOOL = "lattice_save_generated_program";
const RUN_TOOL = "lattice_run_generated_program";
const WORKSPACE_TOOL = "lattice_pi_workspace";
const SHELL_TOOL = "lattice_pi_shell";
const DIAGNOSTICS_TOOL = "lattice_pi_test_diagnostics";
const REPAIR_TOOL = "lattice_pi_apply_repair_proposal";
const SAVE_CONFIRMATION = "Save generated program?";
const RUN_CONFIRMATION = "Run generated program?";
const SHELL_CONFIRMATION = "Run shell command?";
const SERVER_START_TIMEOUT_MS = 60_000;
const PI_RUN_TIMEOUT_MS = 150_000;

function delay(milliseconds) {
  return new Promise((resolveDelay) => setTimeout(resolveDelay, milliseconds));
}

function appendBounded(current, chunk, maximum = 16_000) {
  const next = current + chunk.toString("utf8");
  return next.length > maximum ? next.slice(-maximum) : next;
}

async function getFreePort() {
  const listener = createServer();
  await new Promise((resolveListen, rejectListen) => {
    listener.once("error", rejectListen);
    listener.listen(0, "127.0.0.1", resolveListen);
  });

  const address = listener.address();
  if (address === null || typeof address === "string") {
    throw new Error("Could not reserve a local TCP port.");
  }

  await new Promise((resolveClose, rejectClose) => {
    listener.close((error) => error ? rejectClose(error) : resolveClose());
  });

  return address.port;
}

async function waitForServer(server, serverUrl, getLogs, getStartError) {
  const deadline = Date.now() + SERVER_START_TIMEOUT_MS;
  let lastError = "The endpoint did not become ready.";

  while (Date.now() < deadline) {
    if (getStartError() !== null || server.exitCode !== null || server.signalCode !== null) {
      throw new Error(
        "Lattice.Server exited before becoming ready.\n" +
        String(getStartError() ?? "") + "\n" + getLogs(),
      );
    }

    try {
      const response = await fetch(serverUrl + "/v1/models", {
        signal: AbortSignal.timeout(2_000),
      });
      if (response.ok) {
        const payload = await response.json();
        assert.ok(
          payload.data?.some((model) => model.id === "lattice-next"),
          "Lattice.Server did not advertise lattice-next.",
        );
        return;
      }

      lastError = "Lattice.Server returned HTTP " + response.status + ".";
    } catch (error) {
      lastError = error instanceof Error ? error.message : String(error);
    }

    await delay(250);
  }

  throw new Error(lastError + "\n" + getLogs());
}

function waitForChildExit(child, milliseconds) {
  if (child.exitCode !== null || child.signalCode !== null) {
    return Promise.resolve();
  }

  return Promise.race([
    new Promise((resolveExit) => child.once("exit", resolveExit)),
    delay(milliseconds),
  ]);
}

async function stopProcess(child, processGroup = false) {
  if (!child || child.exitCode !== null || child.signalCode !== null) {
    return;
  }

  try {
    if (processGroup && process.platform !== "win32" && child.pid) {
      process.kill(-child.pid, "SIGTERM");
    } else {
      child.kill("SIGTERM");
    }
  } catch {
    // The process may have exited between the status check and the signal.
  }

  await waitForChildExit(child, 5_000);

  if (child.exitCode === null && child.signalCode === null) {
    try {
      if (processGroup && process.platform !== "win32" && child.pid) {
        process.kill(-child.pid, "SIGKILL");
      } else {
        child.kill("SIGKILL");
      }
    } catch {
      // The process may have exited while cleanup was running.
    }
  }
}

class PiRpcProcess {
  constructor(child, confirmationHandler = (request) => request.title === SAVE_CONFIRMATION) {
    this.child = child;
    this.confirmationHandler = confirmationHandler;
    this.stdoutBuffer = "";
    this.stdout = "";
    this.stderr = "";
    this.records = [];
    this.confirmations = [];
    this.waiters = [];
    this.pendingCommands = new Map();
    this.nextCommandId = 0;
    this.protocolError = null;

    this.exitPromise = new Promise((resolveExit) => {
      child.once("exit", (code, signal) => resolveExit({ code, signal }));
    });

    child.stdout.on("data", (chunk) => {
      this.stdout = appendBounded(this.stdout, chunk, 32_000);
      this.readStdout(chunk);
    });
    child.stderr.on("data", (chunk) => {
      this.stderr = appendBounded(this.stderr, chunk);
    });
    child.once("error", (error) => this.fail(error));
    child.once("exit", (code, signal) => {
      this.fail(new Error(
        "Pi exited unexpectedly (code " + code + ", signal " + signal + ").",
      ));
    });
  }

  fail(error) {
    if (this.protocolError !== null) return;
    this.protocolError = error instanceof Error ? error : new Error(String(error));

    for (const waiter of this.waiters.splice(0)) {
      clearTimeout(waiter.timer);
      waiter.reject(this.protocolError);
    }

    for (const pending of this.pendingCommands.values()) {
      clearTimeout(pending.timer);
      pending.reject(this.protocolError);
    }
    this.pendingCommands.clear();
  }

  readStdout(chunk) {
    this.stdoutBuffer += chunk.toString("utf8");

    let newlineIndex;
    while ((newlineIndex = this.stdoutBuffer.indexOf("\n")) >= 0) {
      let line = this.stdoutBuffer.slice(0, newlineIndex);
      this.stdoutBuffer = this.stdoutBuffer.slice(newlineIndex + 1);
      if (line.endsWith("\r")) line = line.slice(0, -1);
      if (line.length === 0) continue;

      let record;
      try {
        record = JSON.parse(line);
      } catch (error) {
        this.fail(new Error(
          "Pi emitted a non-JSON RPC record: " + line + "\n" +
          (error instanceof Error ? error.message : String(error)),
        ));
        return;
      }

      this.handleRecord(record);
    }
  }

  handleRecord(record) {
    this.records.push(record);

    if (record.type === "response" && typeof record.id === "string") {
      const pending = this.pendingCommands.get(record.id);
      if (pending) {
        this.pendingCommands.delete(record.id);
        clearTimeout(pending.timer);
        pending.resolve(record);
      }
    }

    if (record.type === "extension_ui_request") {
      void this.handleExtensionUiRequest(record).catch((error) => this.fail(error));
    }

    for (let index = this.waiters.length - 1; index >= 0; index--) {
      const waiter = this.waiters[index];
      if (!waiter.predicate(record)) continue;
      this.waiters.splice(index, 1);
      clearTimeout(waiter.timer);
      waiter.resolve(record);
    }
  }

  async handleExtensionUiRequest(request) {
    if (request.method !== "confirm") return;

    this.confirmations.push(request);
    let confirmed = false;

    try {
      confirmed = await this.confirmationHandler(request);
    } catch (error) {
      this.fail(error);
    }

    if (!this.child.stdin.destroyed && this.child.stdin.writable) {
      this.child.stdin.write(JSON.stringify({
        type: "extension_ui_response",
        id: request.id,
        confirmed,
      }) + "\n");
    }

    if (!confirmed && this.protocolError === null) {
      this.fail(new Error(
        "Pi requested an unexpected or declined confirmation: " + request.title,
      ));
    }
  }

  send(record) {
    if (this.protocolError !== null) throw this.protocolError;
    if (this.child.stdin.destroyed || !this.child.stdin.writable) {
      throw new Error("Pi RPC input is closed.");
    }

    this.child.stdin.write(JSON.stringify(record) + "\n");
  }

  waitForRecord(predicate, timeoutMs = 15_000) {
    if (this.protocolError !== null) {
      return Promise.reject(this.protocolError);
    }

    const existing = this.records.find(predicate);
    if (existing) return Promise.resolve(existing);

    return new Promise((resolveRecord, rejectRecord) => {
      const waiter = {
        predicate,
        resolve: resolveRecord,
        reject: rejectRecord,
        timer: setTimeout(() => {
          const index = this.waiters.indexOf(waiter);
          if (index >= 0) this.waiters.splice(index, 1);
          rejectRecord(new Error("Timed out waiting for a Pi RPC record."));
        }, timeoutMs),
      };

      this.waiters.push(waiter);
    });
  }

  async command(type, fields = {}) {
    const id = "lattice-pi-test-" + (++this.nextCommandId);
    const responsePromise = new Promise((resolveResponse, rejectResponse) => {
      const pending = {
        resolve: resolveResponse,
        reject: rejectResponse,
        timer: setTimeout(() => {
          this.pendingCommands.delete(id);
          rejectResponse(new Error("Pi RPC command timed out: " + type));
        }, 15_000),
      };

      this.pendingCommands.set(id, pending);
    });

    try {
      this.send({ id, type, ...fields });
    } catch (error) {
      const pending = this.pendingCommands.get(id);
      if (pending) {
        clearTimeout(pending.timer);
        this.pendingCommands.delete(id);
      }
      throw error;
    }

    const response = await responsePromise;
    if (!response.success) {
      throw new Error(
        "Pi RPC command failed (" + type + "): " + (response.error ?? "unknown error"),
      );
    }

    return response;
  }

  async stop() {
    if (this.child.exitCode !== null || this.child.signalCode !== null) return;

    this.child.stdin.end();
    await Promise.race([this.exitPromise, delay(5_000)]);

    if (this.child.exitCode === null && this.child.signalCode === null) {
      await stopProcess(this.child);
    }
  }
}



async function startPiRpcHost(
  toolName,
  confirmationHandler,
  toolsDirectory = join(REPOSITORY_ROOT, "tools"),
) {
  const temporaryRoot = await mkdtemp(join(tmpdir(), "lattice-pi-run-rpc-"));
  const homeDirectory = join(temporaryRoot, "home");
  const workspace = join(temporaryRoot, "workspace");
  const configDirectory = join(homeDirectory, ".pi", "agent");
  await mkdir(configDirectory, { recursive: true });
  await mkdir(workspace, { recursive: true });

  const port = await getFreePort();
  const serverUrl = "http://127.0.0.1:" + port;
  const modelsPath = join(configDirectory, "models.json");
  await writeFile(
    modelsPath,
    JSON.stringify({
      "$schema": "https://pi.dev/schemas/models.schema.json",
      providers: {
        lattice: {
          name: "Lattice",
          baseUrl: serverUrl + "/v1",
          api: "openai-completions",
          apiKey: "lattice-local",
          authHeader: true,
          compat: {
            supportsDeveloperRole: false,
            supportsReasoningEffort: false,
            supportsStore: false,
            supportsUsageInStreaming: false,
          },
          models: [
            {
              id: "lattice-next",
              name: "Lattice Next",
              reasoning: true,
              input: ["text"],
              cost: {
                input: 0,
                output: 0,
                cacheRead: 0,
                cacheWrite: 0,
              },
              contextWindow: 8192,
              maxTokens: 1024,
            },
          ],
        },
      },
    }, null, 2),
    "utf8",
  );

  let serverOutput = "";
  let serverStartError = null;
  let piRpc = null;
  let cleaned = false;
  const serverEnvironment = { ...process.env, ASPNETCORE_URLS: serverUrl };
  delete serverEnvironment.LATTICE_SERVER_API_KEY;
  serverEnvironment.LATTICE_TOOLS_DIR = toolsDirectory;

  const server = spawn(
    "dotnet",
    [
      "run",
      "--configuration",
      "Release",
      "--no-build",
      "--project",
      "src/Lattice.Server",
      "--",
      "--urls",
      serverUrl,
    ],
    {
      cwd: REPOSITORY_ROOT,
      env: serverEnvironment,
      stdio: ["ignore", "pipe", "pipe"],
      detached: process.platform !== "win32",
    },
  );
  server.stdout.on("data", (chunk) => {
    serverOutput = appendBounded(serverOutput, chunk);
  });
  server.stderr.on("data", (chunk) => {
    serverOutput = appendBounded(serverOutput, chunk);
  });
  server.once("error", (error) => {
    serverStartError = error;
  });

  async function cleanup() {
    if (cleaned) return;
    cleaned = true;

    if (piRpc !== null) {
      await piRpc.stop();
    }
    await stopProcess(server, true);
    await rm(temporaryRoot, { recursive: true, force: true });
  }

  try {
    await waitForServer(
      server,
      serverUrl,
      () => serverOutput,
      () => serverStartError,
    );

    const piEnvironment = {
      ...process.env,
      HOME: homeDirectory,
      NUGET_PACKAGES:
        process.env.NUGET_PACKAGES ?? join(process.env.HOME ?? tmpdir(), ".nuget", "packages"),
      LATTICE_SERVER_URL: serverUrl,
    };
    delete piEnvironment.LATTICE_SERVER_API_KEY;

    const pi = spawn(
      PI_EXECUTABLE,
      [
        "--mode",
        "rpc",
        "--no-session",
        "--offline",
        "--no-mcp",
        "--model",
        "lattice/lattice-next",
        "--tools",
        toolName,
        "--extension",
        PI_EXTENSION,
      ],
      {
        cwd: workspace,
        env: piEnvironment,
        stdio: ["pipe", "pipe", "pipe"],
      },
    );
    piRpc = new PiRpcProcess(pi, confirmationHandler);

    const state = await piRpc.command("get_state");
    assert.equal(state.data?.model?.provider, "lattice");
    assert.equal(state.data?.model?.id, "lattice-next");

    return {
      workspace,
      piRpc,
      cleanup,
      getServerOutput: () => serverOutput,
    };
  } catch (error) {
    const message = error instanceof Error ? error.message : String(error);
    await cleanup();
    throw new Error(
      message +
      "\n\nPi stderr:\n" + (piRpc?.stderr ?? "") +
      "\n\nLattice.Server output:\n" + serverOutput,
      { cause: error },
    );
  }
}



test(
  "real Pi RPC mode runs explicitly approved commands through Pi native shell tools",
  { timeout: 180_000 },
  async () => {
    const shell = process.platform === "win32" ? "powershell" : "bash";
    const nativeCommand = process.platform === "win32"
      ? "Write-Output Lattice_shell_bridge_ok"
      : "printf Lattice_shell_bridge_ok";
    const nativePrompt = process.platform === "win32"
      ? "Run PowerShell command " + nativeCommand + "."
      : "Run bash command " + nativeCommand + ".";
    const confirmations = [];
    const { workspace, piRpc, cleanup, getServerOutput } = await startPiRpcHost(
      [SHELL_TOOL, shell].join(","),
      async (request) => {
        assert.equal(request.title, SHELL_CONFIRMATION);
        confirmations.push(request);
        assert.match(request.message, new RegExp("Shell: " + shell));
        assert.match(request.message, /Working directory:/);
        assert.match(request.message, /Timeout: 120 seconds/);
        const expectedCommand = confirmations.length === 1 ? nativeCommand : "exit 7";
        assert.ok(
          request.message.includes(expectedCommand),
          "Confirmation did not show the exact command. Message: " + JSON.stringify(request.message),
        );
        assert.match(request.message, /not sandboxed/i);
        return true;
      },
    );

    try {
      async function submitShellRequest(prompt, expectedShell) {
        const before = await piRpc.command("get_messages");
        const previousMessages = before.data?.messages;
        assert.ok(Array.isArray(previousMessages), "Pi did not return messages before the shell request.");
        const messageStart = previousMessages.length;
        const recordStart = piRpc.records.length;
        const settled = piRpc.waitForRecord(
          record =>
            record.type === "agent_settled" &&
            piRpc.records.indexOf(record) >= recordStart,
          PI_RUN_TIMEOUT_MS,
        );

        await piRpc.command("prompt", { message: prompt });
        await settled;

        const response = await piRpc.command("get_messages");
        const messages = response.data?.messages;
        assert.ok(Array.isArray(messages), "Pi did not return shell tool messages.");
        const newMessages = messages.slice(messageStart);
        const assistantToolMessage = newMessages.findLast(
          message =>
            message.role === "assistant" &&
            Array.isArray(message.content) &&
            message.content.some(part => part.type === "toolCall" && part.name === SHELL_TOOL),
        );
        assert.ok(
          assistantToolMessage,
          "Pi did not receive the Lattice shell function call for: " + prompt +
            "\\nMessages: " + JSON.stringify(newMessages) +
            "\\nPi stderr: " + piRpc.stderr +
            "\\nLattice.Server output: " + getServerOutput(),
        );

        const toolCall = assistantToolMessage.content.find(
          part => part.type === "toolCall" && part.name === SHELL_TOOL,
        );
        assert.equal(toolCall.arguments.shell, expectedShell);
        const toolResult = messages.find(
          message => message.role === "toolResult" && message.toolCallId === toolCall.id,
        );
        assert.ok(toolResult, "Pi did not record the nested shell tool result.");
        return { toolCall, toolResult };
      }

      const success = await submitShellRequest(nativePrompt, shell);
      assert.equal(success.toolCall.arguments.command, nativeCommand);
      assert.equal(success.toolCall.arguments.timeoutSeconds, 120);
      assert.equal(success.toolResult.isError, false, getPiMessageText(success.toolResult));

      const successReport = JSON.parse(getPiMessageText(success.toolResult));
      assert.equal(successReport.shell, shell);
      assert.equal(successReport.status, "completed");
      assert.equal(successReport.exitCode, 0);
      assert.equal(successReport.exitCodeText, "0");
      assert.equal(typeof successReport.durationSecondsText, "string");
      assert.notEqual(successReport.durationSecondsText, "");
      assert.match(successReport.output, /Lattice_shell_bridge_ok/);
      assert.match(successReport.stdout, /Lattice_shell_bridge_ok/);
      assert.equal(successReport.truncated, false);
      assert.equal(successReport.fullOutputAvailable, false);

      const failCommand = "exit 7";
      const failPrompt = shell === "powershell"
        ? "Run PowerShell command " + failCommand + "."
        : "Run bash command " + failCommand + ".";
      const failed = await submitShellRequest(failPrompt, shell);
      assert.equal(failed.toolCall.arguments.command, failCommand);
      assert.equal(failed.toolResult.isError, true);
      const failureReport = JSON.parse(getPiMessageText(failed.toolResult));
      assert.equal(failureReport.shell, shell);
      assert.equal(failureReport.status, "failed");
      assert.equal(failureReport.exitCode, 7);
      assert.equal(failureReport.exitCodeText, "7");
      assert.equal(typeof failureReport.durationSecondsText, "string");

      assert.equal(confirmations.length, 2, "Every command must request a fresh confirmation.");
      assert.ok(confirmations[0].message.includes(nativeCommand));
      assert.match(confirmations[1].message, /exit 7/);
      assert.ok(confirmations.every(request => request.method === "confirm"));

      if (process.platform !== "win32") {
        const powershell = await submitShellRequest(
          "Run PowerShell command Write-Output should_not_run.",
          "powershell",
        );
        assert.equal(powershell.toolCall.arguments.command, "Write-Output should_not_run");
        assert.equal(powershell.toolResult.isError, true);
        assert.match(getPiMessageText(powershell.toolResult), /powershell.*not available/i);
        assert.equal(confirmations.length, 2, "An unavailable shell must fail without prompting or falling back.");
      }

      console.log(
        "Pi RPC shell bridge passed: approved " + shell +
          " commands returned stdout and exit status; non-zero exit was returned as a failed tool result.",
      );
    } catch (error) {
      const message = error instanceof Error ? error.message : String(error);
      throw new Error(
        message +
          "\\n\\nPi stderr:\\n" + piRpc.stderr +
          "\\n\\nLattice.Server output:\\n" + getServerOutput(),
        { cause: error },
      );
    } finally {
      await cleanup();
    }
  },
);


test(
  "real Pi RPC mode delegates Lattice workspace requests to native Pi file tools",
  { timeout: 180_000 },
  async () => {
    const nativeTools = [WORKSPACE_TOOL, "read", "write", "edit", "grep", "find", "ls"];
    const { workspace, piRpc, cleanup, getServerOutput } = await startPiRpcHost(
      nativeTools.join(","),
    );

    try {
      await writeFile(
        join(workspace, "README.md"),
        "# Workspace fixture\nORIGINAL MARKER\n",
        "utf8",
      );

      async function submitAndGetToolResult(prompt, expectedOperation, expectedFailure = false) {
        const before = await piRpc.command("get_messages");
        const previousMessages = before.data?.messages;
        assert.ok(Array.isArray(previousMessages), "Pi did not return the messages before the workspace request.");
        const messageStart = previousMessages.length;
        const recordStart = piRpc.records.length;
        const settled = piRpc.waitForRecord(
          record =>
            record.type === "agent_settled" &&
            piRpc.records.indexOf(record) >= recordStart,
          PI_RUN_TIMEOUT_MS,
        );

        await piRpc.command("prompt", { message: prompt });
        await settled;

        const response = await piRpc.command("get_messages");
        const messages = response.data?.messages;
        assert.ok(Array.isArray(messages), "Pi did not return workspace tool messages.");
        const newMessages = messages.slice(messageStart);

        const assistantToolMessage = newMessages.findLast(
          message =>
            message.role === "assistant" &&
            Array.isArray(message.content) &&
            message.content.some(part => part.type === "toolCall" && part.name === WORKSPACE_TOOL),
        );
        assert.ok(
          assistantToolMessage,
          "Pi did not receive the Lattice workspace function call for: " + prompt +
            "\\nMessages: " + JSON.stringify(messages) +
            "\\nPi stderr: " + piRpc.stderr +
            "\\nLattice.Server output: " + getServerOutput(),
        );

        const toolCall = assistantToolMessage.content.find(
          part => part.type === "toolCall" && part.name === WORKSPACE_TOOL,
        );
        assert.equal(toolCall.arguments.operation, expectedOperation);

        const toolResult = messages.find(
          message => message.role === "toolResult" && message.toolCallId === toolCall.id,
        );
        assert.ok(toolResult, "Pi did not record the nested native tool result.");
        assert.equal(toolResult.isError, expectedFailure, getPiMessageText(toolResult));

        return { toolCall, toolResult, messages };
      }

      const read = await submitAndGetToolResult("read file README.md", "read");
      assert.equal(read.toolCall.arguments.path, "README.md");
      assert.match(getPiMessageText(read.toolResult), /ORIGINAL MARKER/);

      const edit = await submitAndGetToolResult(
        "edit file README.md replacing ORIGINAL MARKER with REVISED MARKER",
        "edit",
      );
      assert.equal(edit.toolCall.arguments.path, "README.md");
      assert.equal(edit.toolCall.arguments.oldText, "ORIGINAL MARKER");
      assert.equal(edit.toolCall.arguments.newText, "REVISED MARKER");
      assert.match(getPiMessageText(edit.toolResult), /Successfully replaced 1 block/);

      const reread = await submitAndGetToolResult("read file README.md", "read");
      assert.match(getPiMessageText(reread.toolResult), /REVISED MARKER/);

      const grep = await submitAndGetToolResult(
        "search for REVISED MARKER in README.md",
        "grep",
      );
      assert.equal(grep.toolCall.arguments.pattern, "REVISED MARKER");
      assert.equal(grep.toolCall.arguments.path, "README.md");
      assert.match(getPiMessageText(grep.toolResult), /REVISED MARKER/);

      const find = await submitAndGetToolResult(
        "find files matching *.md in ./",
        "find",
      );
      assert.equal(find.toolCall.arguments.pattern, "*.md");
      assert.equal(find.toolCall.arguments.path, "./");
      assert.match(getPiMessageText(find.toolResult), /README\.md/);

      const list = await submitAndGetToolResult("list files in ./", "list");
      assert.equal(list.toolCall.arguments.path, "./");
      assert.match(getPiMessageText(list.toolResult), /README\.md/);

      const write = await submitAndGetToolResult(
        "write file NOTES.txt with content hello from Lattice",
        "write",
      );
      assert.equal(write.toolCall.arguments.path, "NOTES.txt");
      assert.equal(write.toolCall.arguments.content, "hello from Lattice");
      assert.equal(await readFile(join(workspace, "NOTES.txt"), "utf8"), "hello from Lattice");

      const missingRead = await submitAndGetToolResult(
        "read file missing.txt",
        "read",
        true,
      );
      assert.match(getPiMessageText(missingRead.toolResult), /"status":"failed"/);
      const finalAssistant = missingRead.messages.findLast(message => message.role === "assistant");
      assert.ok(finalAssistant, "Lattice did not return a final response for the failed workspace operation.");
      assert.match(getPiMessageText(finalAssistant), /workspace operation failed/i);

      assert.equal(piRpc.confirmations.length, 0);
      console.log(
        "Pi RPC workspace bridge passed: Lattice invoked Pi read, edit, grep, find, ls, and write tools.",
      );
    } catch (error) {
      const message = error instanceof Error ? error.message : String(error);
      throw new Error(
        message +
          "\\n\\nPi stderr:\\n" + piRpc.stderr +
          "\\n\\nLattice.Server output:\\n" + getServerOutput(),
        { cause: error },
      );
    } finally {
      await cleanup();
    }
  },
);


function getPiMessageText(message) {
  return Array.isArray(message.content)
    ? message.content
        .filter((part) => part.type === "text")
        .map((part) => part.text)
        .join("\n")
    : String(message.content ?? "");
}

test(
  "real Pi RPC mode completes the Lattice generation-and-save tool round trip",
  { timeout: 180_000 },
  async () => {
    const temporaryRoot = await mkdtemp(join(tmpdir(), "lattice-pi-rpc-"));
    const homeDirectory = join(temporaryRoot, "home");
    const workspace = join(temporaryRoot, "workspace");
    const configDirectory = join(homeDirectory, ".pi", "agent");
    await mkdir(configDirectory, { recursive: true });
    await mkdir(workspace, { recursive: true });

    const port = await getFreePort();
    const serverUrl = "http://127.0.0.1:" + port;
    const modelsPath = join(configDirectory, "models.json");
    await writeFile(
      modelsPath,
      JSON.stringify({
        "$schema": "https://pi.dev/schemas/models.schema.json",
        providers: {
          lattice: {
            name: "Lattice",
            baseUrl: serverUrl + "/v1",
            api: "openai-completions",
            apiKey: "lattice-local",
            authHeader: true,
            compat: {
              supportsDeveloperRole: false,
              supportsReasoningEffort: false,
              supportsStore: false,
              supportsUsageInStreaming: false,
            },
            models: [
              {
                id: "lattice-next",
                name: "Lattice Next",
                reasoning: true,
                input: ["text"],
                cost: {
                  input: 0,
                  output: 0,
                  cacheRead: 0,
                  cacheWrite: 0,
                },
                contextWindow: 8192,
                maxTokens: 1024,
              },
            ],
          },
        },
      }, null, 2),
      "utf8",
    );

    let serverOutput = "";
    let serverStartError = null;
    const serverEnvironment = { ...process.env, ASPNETCORE_URLS: serverUrl };
    delete serverEnvironment.LATTICE_SERVER_API_KEY;
    serverEnvironment.LATTICE_TOOLS_DIR = join(REPOSITORY_ROOT, "tools");

    const server = spawn(
      "dotnet",
      [
        "run",
        "--configuration",
        "Release",
        "--no-build",
        "--project",
        "src/Lattice.Server",
        "--",
        "--urls",
        serverUrl,
      ],
      {
        cwd: REPOSITORY_ROOT,
        env: serverEnvironment,
        stdio: ["ignore", "pipe", "pipe"],
        detached: process.platform !== "win32",
      },
    );
    server.stdout.on("data", (chunk) => {
      serverOutput = appendBounded(serverOutput, chunk);
    });
    server.stderr.on("data", (chunk) => {
      serverOutput = appendBounded(serverOutput, chunk);
    });
    server.once("error", (error) => {
      serverStartError = error;
    });

    let piRpc = null;

    try {
      await waitForServer(
        server,
        serverUrl,
        () => serverOutput,
        () => serverStartError,
      );

      const piEnvironment = {
        ...process.env,
        HOME: homeDirectory,
        LATTICE_SERVER_URL: serverUrl,
      };
      delete piEnvironment.LATTICE_SERVER_API_KEY;

      const pi = spawn(
        PI_EXECUTABLE,
        [
          "--mode",
          "rpc",
          "--no-session",
          "--offline",
          "--no-mcp",
          "--model",
          "lattice/lattice-next",
          "--tools",
          SAVE_TOOL,
          "--extension",
          PI_EXTENSION,
        ],
        {
          cwd: workspace,
          env: piEnvironment,
          stdio: ["pipe", "pipe", "pipe"],
        },
      );
      piRpc = new PiRpcProcess(pi);

      const state = await piRpc.command("get_state");
      assert.equal(state.data?.model?.provider, "lattice");
      assert.equal(state.data?.model?.id, "lattice-next");

      const settled = piRpc.waitForRecord(
        (record) => record.type === "agent_settled",
        PI_RUN_TIMEOUT_MS,
      );
      await piRpc.command("prompt", { message: "Write Pong in Python." });
      await settled;

      if (piRpc.protocolError !== null) {
        throw piRpc.protocolError;
      }

      const messageResponse = await piRpc.command("get_messages");
      const messages = messageResponse.data?.messages;
      assert.ok(Array.isArray(messages), "Pi did not return its session messages.");

      const assistantToolMessage = messages.find(
        (message) =>
          message.role === "assistant" &&
          Array.isArray(message.content) &&
          message.content.some(
            (part) => part.type === "toolCall" && part.name === SAVE_TOOL,
          ),
      );
      assert.ok(
        assistantToolMessage,
        "Pi did not receive the Lattice save function call.\n" +
        "Messages: " + JSON.stringify(messages) + "\n" +
        "Pi stderr: " + piRpc.stderr,
      );

      const toolCall = assistantToolMessage.content.find(
        (part) => part.type === "toolCall" && part.name === SAVE_TOOL,
      );
      assert.deepEqual(toolCall.arguments, {
        subject: "Pong",
        language: "python",
      });

      const toolResult = messages.find(
        (message) =>
          message.role === "toolResult" && message.toolCallId === toolCall.id,
      );
      assert.ok(toolResult, "Pi did not record the result for the matching tool call.");
      assert.equal(toolResult.isError, false);

      const toolMessageIndex = messages.indexOf(toolResult);
      const finalAssistantMessage = messages
        .slice(toolMessageIndex + 1)
        .findLast((message) => message.role === "assistant");
      assert.ok(finalAssistantMessage, "Pi did not receive a final assistant response.");

      const finalText = Array.isArray(finalAssistantMessage.content)
        ? finalAssistantMessage.content
            .filter((part) => part.type === "text")
            .map((part) => part.text)
            .join("\n")
        : String(finalAssistantMessage.content ?? "");
      assert.match(
        finalText,
        /The client reported: Saved .+\.py\./i,
        "Lattice did not consume the client tool result and format its declared response.",
      );

      assert.equal(piRpc.confirmations.length, 1);
      assert.equal(piRpc.confirmations[0].title, SAVE_CONFIRMATION);
      assert.match(piRpc.confirmations[0].message, /Existing files are never overwritten/);

      const savedFiles = (await readdir(workspace)).filter((name) => name.endsWith(".py"));
      assert.equal(savedFiles.length, 1, "The Pi extension did not save exactly one Python source file.");
      assert.match(savedFiles[0], /^[A-Za-z0-9_-]+\.py$/);
      const source = await readFile(join(workspace, savedFiles[0]), "utf8");
      assert.ok(source.length > 100, "The saved generated source was unexpectedly small.");

      console.log(
        "Pi RPC round trip passed: " + SAVE_TOOL + " saved " + savedFiles[0] +
        ", returned the client result, and received Lattice's final response.",
      );
    } catch (error) {
      const message = error instanceof Error ? error.message : String(error);
      throw new Error(
        message +
        "\n\nPi stderr:\n" + (piRpc?.stderr ?? "") +
        "\n\nLattice.Server output:\n" + serverOutput,
        { cause: error },
      );
    } finally {
      if (piRpc !== null) {
        await piRpc.stop();
      }
      await stopProcess(server, true);
      await rm(temporaryRoot, { recursive: true, force: true });
    }
  },
);


test(
  "real Pi RPC mode completes the Lattice generate-save-run-observe round trip",
  { timeout: 180_000 },
  async () => {
    let workspace = "";
    const host = await startPiRpcHost(
      RUN_TOOL,
      async (request) => {
        if (request.title === SAVE_CONFIRMATION) {
          assert.match(request.message, /Existing files are never overwritten/);
          return true;
        }

        if (request.title === RUN_CONFIRMATION) {
          const savedFiles = (await readdir(workspace)).filter((name) => name.endsWith(".py"));
          assert.equal(savedFiles.length, 1, "The run confirmation arrived before one program was saved.");

          const source = await readFile(join(workspace, savedFiles[0]), "utf8");
          assert.match(
            source,
            /^\s*print\(["']Hello, world!["']\)\s*$/,
            "Refusing to execute source that is not the expected harmless Hello World program.",
          );
          assert.match(request.message, /current permissions/i);
          assert.match(request.message, /not sandboxed/i);
          assert.match(request.message, /No dependencies will be installed/i);
          assert.match(request.message, /stdout to equal/);
          return true;
        }

        return false;
      },
    );

    workspace = host.workspace;
    const { piRpc } = host;

    try {
      const settled = piRpc.waitForRecord(
        (record) => record.type === "agent_settled",
        PI_RUN_TIMEOUT_MS,
      );
      await piRpc.command("prompt", {
        message: 'Run a Hello World program in Python and verify stdout equals "Hello, world!".',
      });
      await settled;

      if (piRpc.protocolError !== null) {
        throw piRpc.protocolError;
      }

      const messageResponse = await piRpc.command("get_messages");
      const messages = messageResponse.data?.messages;
      assert.ok(Array.isArray(messages), "Pi did not return its session messages.");

      const assistantToolMessage = messages.find(
        (message) =>
          message.role === "assistant" &&
          Array.isArray(message.content) &&
          message.content.some(
            (part) => part.type === "toolCall" && part.name === RUN_TOOL,
          ),
      );
      assert.ok(
        assistantToolMessage,
        "Pi did not receive the Lattice run function call.\n" +
        "Messages: " + JSON.stringify(messages) + "\n" +
        "Pi stderr: " + piRpc.stderr,
      );

      const toolCall = assistantToolMessage.content.find(
        (part) => part.type === "toolCall" && part.name === RUN_TOOL,
      );
      assert.match(toolCall.arguments.subject, /hello world/i);
      assert.equal(toolCall.arguments.language, "python");
      assert.equal(toolCall.arguments.expectedOutput, '"Hello, world!"');

      const toolResult = messages.find(
        (message) =>
          message.role === "toolResult" && message.toolCallId === toolCall.id,
      );
      assert.ok(toolResult, "Pi did not record the result for the matching run call.");
      assert.equal(toolResult.isError, false);

      const reportText = getPiMessageText(toolResult);
      let report;
      try {
        report = JSON.parse(reportText);
      } catch (error) {
        throw new Error(
          "The Pi run tool did not return a structured process report: " + reportText,
          { cause: error },
        );
      }

      assert.equal(report.status, "exited");
      assert.equal(report.exitCode, 0);
      assert.equal(report.exitCodeText, "0");
      assert.equal(report.stdout, "Hello, world!\n");
      assert.equal(report.stderr, "");
      assert.equal(report.syntaxStatus, "passed");
      assert.equal(report.importStatus, "checked");
      assert.deepEqual(report.imports, []);
      assert.deepEqual(report.unresolvedImports, []);
      assert.equal(report.processOutcome, "process-succeeded");
      assert.equal(report.acceptanceAssessment, "passed");
      assert.equal(report.acceptanceCheck.criterion, "stdout-equals");
      assert.equal(report.acceptanceCheck.expectedOutput, "Hello, world!");
      assert.equal(report.acceptanceCheck.passed, true);
      assert.equal(report.goalAssessment, "unverified");
      assert.equal(report.nextAction, "verify-application-behavior");

      assert.deepEqual(
        piRpc.confirmations.map((request) => request.title),
        [SAVE_CONFIRMATION, RUN_CONFIRMATION],
        "Saving and execution must have separate confirmations in the correct order.",
      );

      const savedFiles = (await readdir(workspace)).filter((name) => name.endsWith(".py"));
      assert.equal(savedFiles.length, 1, "The Pi extension did not save exactly one Python source file.");
      const savedSource = await readFile(join(workspace, savedFiles[0]), "utf8");
      assert.match(savedSource, /^\s*print\(["']Hello, world!["']\)\s*$/);

      const toolMessageIndex = messages.indexOf(toolResult);
      const finalAssistantMessage = messages
        .slice(toolMessageIndex + 1)
        .findLast((message) => message.role === "assistant");
      assert.ok(finalAssistantMessage, "Pi did not receive Lattice's final run response.");

      const finalText = getPiMessageText(finalAssistantMessage);
      assert.match(finalText, /Execution report:/i);
      assert.match(finalText, /Hello, world!/);
      assert.match(finalText, /process-succeeded/);
      assert.match(finalText, /acceptanceAssessment.*passed/);
      assert.match(finalText, /The explicitly requested stdout criterion passed/);
      assert.match(finalText, /does not verify broader application behavior/);

      console.log(
        "Pi RPC run round trip passed: " + savedFiles[0] +
        " was inspected before approval, executed after separate confirmation, " +
        "and its structured process result returned to Lattice.",
      );
    } catch (error) {
      const message = error instanceof Error ? error.message : String(error);
      throw new Error(
        message +
        "\n\nPi stderr:\n" + piRpc.stderr +
        "\n\nLattice.Server output:\n" + host.getServerOutput(),
        { cause: error },
      );
    } finally {
      await host.cleanup();
    }
  },
);


test(
  "real Pi RPC mode reports a failed explicit stdout acceptance criterion",
  { timeout: 180_000 },
  async () => {
    let workspace = "";
    const host = await startPiRpcHost(
      RUN_TOOL,
      async (request) => {
        if (request.title === SAVE_CONFIRMATION) {
          return true;
        }

        if (request.title === RUN_CONFIRMATION) {
          const savedFiles = (await readdir(workspace)).filter((name) => name.endsWith(".py"));
          assert.equal(savedFiles.length, 1);

          const source = await readFile(join(workspace, savedFiles[0]), "utf8");
          assert.match(
            source,
            /^\s*print\(["']Hello, world!["']\)\s*$/,
            "Refusing to execute anything other than the expected harmless Hello World program.",
          );
          assert.match(request.message, /stdout to equal/);
          assert.match(request.message, /not sandboxed/i);
          return true;
        }

        return false;
      },
    );

    workspace = host.workspace;
    const { piRpc } = host;

    try {
      const settled = piRpc.waitForRecord(
        (record) => record.type === "agent_settled",
        PI_RUN_TIMEOUT_MS,
      );
      await piRpc.command("prompt", {
        message: 'Run a Hello World program in Python and verify stdout equals "Goodbye!".',
      });
      await settled;

      if (piRpc.protocolError !== null) {
        throw piRpc.protocolError;
      }

      const messageResponse = await piRpc.command("get_messages");
      const messages = messageResponse.data?.messages;
      assert.ok(Array.isArray(messages));

      const assistantToolMessage = messages.find(
        (message) =>
          message.role === "assistant" &&
          Array.isArray(message.content) &&
          message.content.some((part) => part.type === "toolCall" && part.name === RUN_TOOL),
      );
      assert.ok(assistantToolMessage, "Pi did not receive the run tool call.");

      const toolCall = assistantToolMessage.content.find(
        (part) => part.type === "toolCall" && part.name === RUN_TOOL,
      );
      assert.equal(toolCall.arguments.expectedOutput, '"Goodbye!"');

      const toolResult = messages.find(
        (message) =>
          message.role === "toolResult" && message.toolCallId === toolCall.id,
      );
      assert.ok(toolResult, "Pi did not record the run result.");
      assert.equal(toolResult.isError, true, "A failed acceptance check must be reported as a failed tool result.");

      const reportText = getPiMessageText(toolResult);
      const report = JSON.parse(reportText);
      assert.equal(report.status, "exited");
      assert.equal(report.exitCode, 0);
      assert.equal(report.stdout, "Hello, world!\n");
      assert.equal(report.acceptanceAssessment, "failed");
      assert.equal(report.acceptanceCheck.criterion, "stdout-equals");
      assert.equal(report.acceptanceCheck.expectedOutput, "Goodbye!");
      assert.equal(report.acceptanceCheck.actualOutput, "Hello, world!\n");
      assert.equal(report.acceptanceCheck.passed, false);
      assert.equal(report.goalAssessment, "unverified");

      assert.deepEqual(
        piRpc.confirmations.map((request) => request.title),
        [SAVE_CONFIRMATION, RUN_CONFIRMATION],
      );

      const toolMessageIndex = messages.indexOf(toolResult);
      const finalAssistantMessage = messages
        .slice(toolMessageIndex + 1)
        .findLast((message) => message.role === "assistant");
      assert.ok(finalAssistantMessage, "Lattice did not receive the failed acceptance result.");
      const finalText = getPiMessageText(finalAssistantMessage);
      assert.match(finalText, /Execution report:/i);
      assert.match(finalText, /acceptanceAssessment.*failed/);
      assert.match(finalText, /The process ran, but its stdout did not match/);

      console.log(
        "Pi RPC acceptance-failure round trip passed: the safe Hello World program ran, " +
        "the mismatched stdout criterion was marked failed, and the result returned to Lattice.",
      );
    } catch (error) {
      const message = error instanceof Error ? error.message : String(error);
      throw new Error(
        message +
        "\n\nPi stderr:\n" + piRpc.stderr +
        "\n\nLattice.Server output:\n" + host.getServerOutput(),
        { cause: error },
      );
    } finally {
      await host.cleanup();
    }
  },
);

test(
  "real Pi RPC mode completes the Lattice JavaScript generate-save-run-observe round trip",
  { timeout: 180_000 },
  async () => {
    let workspace = "";
    const host = await startPiRpcHost(
      RUN_TOOL,
      async (request) => {
        if (request.title === SAVE_CONFIRMATION) {
          assert.match(request.message, /Existing files are never overwritten/);
          return true;
        }

        if (request.title === RUN_CONFIRMATION) {
          const savedFiles = (await readdir(workspace)).filter((name) => name.endsWith(".js"));
          assert.equal(savedFiles.length, 1, "The run confirmation arrived before one JavaScript file was saved.");

          const source = await readFile(join(workspace, savedFiles[0]), "utf8");
          assert.match(
            source,
            /^\s*console\.log\(["']Hello, world!["']\);?\s*$/,
            "Refusing to execute source that is not the expected harmless JavaScript Hello World program.",
          );
          assert.match(request.message, /javascript syntax check passed/i);
          assert.match(request.message, /not sandboxed/i);
          assert.match(request.message, /No dependencies will be installed/i);
          return true;
        }

        return false;
      },
    );

    workspace = host.workspace;
    const { piRpc } = host;

    try {
      const settled = piRpc.waitForRecord(
        (record) => record.type === "agent_settled",
        PI_RUN_TIMEOUT_MS,
      );
      await piRpc.command("prompt", {
        message: "Run a Hello World program in JavaScript.",
      });
      await settled;

      if (piRpc.protocolError !== null) {
        throw piRpc.protocolError;
      }

      const messageResponse = await piRpc.command("get_messages");
      const messages = messageResponse.data?.messages;
      assert.ok(Array.isArray(messages), "Pi did not return its session messages.");

      const assistantToolMessage = messages.find(
        (message) =>
          message.role === "assistant" &&
          Array.isArray(message.content) &&
          message.content.some(
            (part) => part.type === "toolCall" && part.name === RUN_TOOL,
          ),
      );
      assert.ok(
        assistantToolMessage,
        "Pi did not receive the Lattice JavaScript run function call.\n" +
        "Messages: " + JSON.stringify(messages) + "\n" +
        "Pi stderr: " + piRpc.stderr,
      );

      const toolCall = assistantToolMessage.content.find(
        (part) => part.type === "toolCall" && part.name === RUN_TOOL,
      );
      assert.match(toolCall.arguments.subject, /hello world/i);
      assert.equal(toolCall.arguments.language, "javascript");

      const toolResult = messages.find(
        (message) =>
          message.role === "toolResult" && message.toolCallId === toolCall.id,
      );
      assert.ok(toolResult, "Pi did not record the result for the JavaScript run call.");
      assert.equal(toolResult.isError, false);

      const reportText = getPiMessageText(toolResult);
      let report;
      try {
        report = JSON.parse(reportText);
      } catch (error) {
        throw new Error(
          "The JavaScript run tool did not return a structured process report: " + reportText,
          { cause: error },
        );
      }

      assert.equal(report.language, "javascript");
      assert.equal(report.interpreter, "node");
      assert.equal(report.status, "exited");
      assert.equal(report.exitCode, 0);
      assert.equal(report.stdout, "Hello, world!\n");
      assert.equal(report.stderr, "");
      assert.equal(report.syntaxStatus, "passed");
      assert.equal(report.importStatus, "checked");
      assert.deepEqual(report.imports, []);
      assert.deepEqual(report.unresolvedImports, []);
      assert.equal(report.processOutcome, "process-succeeded");
      assert.equal(report.goalAssessment, "unverified");
      assert.equal(report.nextAction, "verify-application-behavior");

      assert.deepEqual(
        piRpc.confirmations.map((request) => request.title),
        [SAVE_CONFIRMATION, RUN_CONFIRMATION],
        "JavaScript saving and execution must have separate confirmations in the correct order.",
      );

      const savedFiles = (await readdir(workspace)).filter((name) => name.endsWith(".js"));
      assert.equal(savedFiles.length, 1);
      const savedSource = await readFile(join(workspace, savedFiles[0]), "utf8");
      assert.match(savedSource, /^\s*console\.log\(["']Hello, world!["']\);?\s*$/);

      const toolMessageIndex = messages.indexOf(toolResult);
      const finalAssistantMessage = messages
        .slice(toolMessageIndex + 1)
        .findLast((message) => message.role === "assistant");
      assert.ok(finalAssistantMessage, "Pi did not receive Lattice's final JavaScript run response.");

      const finalText = getPiMessageText(finalAssistantMessage);
      assert.match(finalText, /Execution report:/i);
      assert.match(finalText, /Hello, world!/);
      assert.match(finalText, /process-succeeded/);
      assert.match(finalText, /Program execution succeeded/);
      assert.match(finalText, /does not verify broader application behavior/);

      console.log(
        "Pi RPC JavaScript run round trip passed: " + savedFiles[0] +
        " was inspected before approval, executed with Node after separate confirmation, " +
        "and its structured process result returned to Lattice.",
      );
    } catch (error) {
      const message = error instanceof Error ? error.message : String(error);
      throw new Error(
        message +
        "\n\nPi stderr:\n" + piRpc.stderr +
        "\n\nLattice.Server output:\n" + host.getServerOutput(),
        { cause: error },
      );
    } finally {
      await host.cleanup();
    }
  },
);


test(
  "real Pi RPC mode follows failing test evidence to a workspace source read",
  { timeout: 180_000, skip: process.platform === "win32" },
  async () => {
    const toolsDirectory = await mkdtemp(join(tmpdir(), "lattice-pi-diagnostics-tools-"));
    let host = null;

    try {
      for (const toolDirectory of ["pi-shell", "pi-workspace", "pi-test-diagnostics"]) {
        const targetDirectory = join(toolsDirectory, toolDirectory);
        await mkdir(targetDirectory, { recursive: true });
        await copyFile(
          join(REPOSITORY_ROOT, "tools", toolDirectory, "tool.json"),
          join(targetDirectory, "tool.json"),
        );
        if (toolDirectory !== "pi-test-diagnostics") {
          await copyFile(
            join(REPOSITORY_ROOT, "tools", toolDirectory, "main.py"),
            join(targetDirectory, "main.py"),
          );
        }
      }

      await writeFile(
        join(toolsDirectory, "pi-test-diagnostics", "main.py"),
        "# Client-only capability; Pi executes its registered extension tool.\n",
        "utf8",
      );

      const shellManifestPath = join(toolsDirectory, "pi-shell", "tool.json");
      const shellManifest = JSON.parse(await readFile(shellManifestPath, "utf8"));
      const command = [
        "printf '%s\\n' " +
          "'failed Sample.Tests.RepairTests.Detects_invalid_state (1ms)' " +
          "'   at Sample.Tests.RepairTests.Detects_invalid_state() in src/FailureTarget.cs:line 5'",
        "exit 1",
      ].join(" ; ");
      shellManifest.intents.unshift({
        pattern: "run {target:word} tests",
        arguments: {
          shell: "bash",
          command,
          timeoutSeconds: 120,
        },
        response: "Test command result: {result}",
      });
      await writeFile(shellManifestPath, JSON.stringify(shellManifest, null, 2) + "\n", "utf8");

      const confirmations = [];
      host = await startPiRpcHost(
        ["bash", "read", SHELL_TOOL, DIAGNOSTICS_TOOL, WORKSPACE_TOOL].join(","),
        async (request) => {
          assert.equal(request.title, SHELL_CONFIRMATION);
          confirmations.push(request);
          assert.match(request.message, /Shell: bash/);
          assert.match(request.message, /Working directory:/);
          assert.match(request.message, /Timeout: 120 seconds/);
          assert.ok(request.message.includes(command), "Approval did not show the exact test command.");
          assert.match(request.message, /not sandboxed/i);
          return true;
        },
        toolsDirectory,
      );

      const { workspace, piRpc, getServerOutput } = host;
      await mkdir(join(workspace, "src"), { recursive: true });
      await writeFile(
        join(workspace, "src", "FailureTarget.cs"),
        [
          "namespace Sample;",
          "",
          "public static class FailureTarget",
          "{",
          '    public const string EvidenceMarker = "source-inspection-confirmed";',
          "}",
          "",
        ].join("\n"),
        "utf8",
      );

      const before = await piRpc.command("get_messages");
      const previousMessages = before.data?.messages;
      assert.ok(Array.isArray(previousMessages), "Pi did not return messages before the diagnostic workflow.");
      const messageStart = previousMessages.length;
      const recordStart = piRpc.records.length;
      const settled = piRpc.waitForRecord(
        (record) =>
          record.type === "agent_settled" &&
          piRpc.records.indexOf(record) >= recordStart,
        PI_RUN_TIMEOUT_MS,
      );

      await piRpc.command("prompt", {
        message:
          "Run failing tests, then diagnose test failure now, then read diagnosed source file now.",
      });
      await settled;

      if (piRpc.protocolError !== null) {
        throw piRpc.protocolError;
      }

      const response = await piRpc.command("get_messages");
      const messages = response.data?.messages;
      assert.ok(Array.isArray(messages), "Pi did not return the evidence-guided workflow messages.");
      const newMessages = messages.slice(messageStart);
      const toolCalls = newMessages
        .filter((message) => message.role === "assistant" && Array.isArray(message.content))
        .flatMap((message) => message.content.filter((part) => part.type === "toolCall"));

      assert.deepEqual(
        toolCalls.map((call) => call.name),
        [SHELL_TOOL, DIAGNOSTICS_TOOL, WORKSPACE_TOOL],
        "The failure evidence should drive exactly the approved test, diagnostic, and source-read steps.",
      );

      const findResult = (call) => {
        const result = newMessages.find(
          (message) => message.role === "toolResult" && message.toolCallId === call.id,
        );
        assert.ok(result, "Pi did not record the result for " + call.name + ".");
        return result;
      };

      const shellCall = toolCalls[0];
      assert.equal(shellCall.arguments.command, command);
      const shellResult = findResult(shellCall);
      assert.equal(shellResult.isError, true);
      const shellReport = JSON.parse(getPiMessageText(shellResult));
      assert.equal(shellReport.status, "failed");
      assert.equal(shellReport.exitCode, 1);
      assert.match(shellReport.stdout, /Detects_invalid_state/);

      const diagnosticsCall = toolCalls[1];
      const diagnosticsResult = findResult(diagnosticsCall);
      assert.equal(diagnosticsResult.isError, false);
      const diagnosticsReport = JSON.parse(getPiMessageText(diagnosticsResult));
      assert.equal(diagnosticsReport.status, "diagnosed");
      assert.equal(diagnosticsReport.failedTest, "Sample.Tests.RepairTests.Detects_invalid_state");
      assert.equal(diagnosticsReport.sourceFile, "src/FailureTarget.cs");
      assert.equal(diagnosticsReport.sourceLine, 5);
      assert.equal(diagnosticsCall.arguments.output, shellReport.stdout);

      const workspaceCall = toolCalls[2];
      assert.equal(workspaceCall.arguments.operation, "read");
      assert.equal(workspaceCall.arguments.path, "src/FailureTarget.cs");
      const workspaceResult = findResult(workspaceCall);
      assert.equal(workspaceResult.isError, false);
      const workspaceReport = JSON.parse(getPiMessageText(workspaceResult));
      assert.equal(workspaceReport.status, "completed");
      assert.equal(workspaceReport.sourceFile, "src/FailureTarget.cs");
      assert.equal(workspaceReport.truncated, false);
      assert.match(workspaceReport.output, /source-inspection-confirmed/);

      assert.equal(confirmations.length, 1, "Only the shell command should require a fresh execution approval.");
      assert.equal(confirmations[0].title, SHELL_CONFIRMATION);

      console.log(
        "Pi RPC evidence-guided inspection passed: a failed approved test command produced one " +
        "workspace-bounded source location, which was read through Pi's native file tool.",
      );
    } catch (error) {
      const message = error instanceof Error ? error.message : String(error);
      throw new Error(
        message +
          "\n\nPi stderr:\n" + (host?.piRpc?.stderr ?? "") +
          "\n\nLattice.Server output:\n" + (host?.getServerOutput?.() ?? ""),
        { cause: error },
      );
    } finally {
      if (host !== null) {
        await host.cleanup();
      }
      await rm(toolsDirectory, { recursive: true, force: true });
    }
  },
);


test(
  "real Pi RPC mode applies one exact inspected patch and verifies its .NET test target",
  { timeout: 300_000, skip: process.platform === "win32" },
  async () => {
    const toolsDirectory = await mkdtemp(join(tmpdir(), "lattice-pi-repair-tools-"));
    let host = null;

    try {
      for (const toolDirectory of [
        "pi-shell",
        "pi-workspace",
        "pi-test-diagnostics",
        "pi-repair",
      ]) {
        const targetDirectory = join(toolsDirectory, toolDirectory);
        await mkdir(targetDirectory, { recursive: true });
        await copyFile(
          join(REPOSITORY_ROOT, "tools", toolDirectory, "tool.json"),
          join(targetDirectory, "tool.json"),
        );

        if (toolDirectory === "pi-shell" || toolDirectory === "pi-workspace") {
          await copyFile(
            join(REPOSITORY_ROOT, "tools", toolDirectory, "main.py"),
            join(targetDirectory, "main.py"),
          );
        } else {
          await writeFile(
            join(targetDirectory, "main.py"),
            "# Client-only capability; Pi executes its registered extension tool.\n",
            "utf8",
          );
        }
      }

      const command = 'dotnet test --project "Repair.Tests.csproj" --configuration Release --verbosity quiet';
      const shellManifestPath = join(toolsDirectory, "pi-shell", "tool.json");
      const shellManifest = JSON.parse(await readFile(shellManifestPath, "utf8"));
      shellManifest.intents.unshift({
        pattern: "run {target:word} tests",
        arguments: {
          shell: "bash",
          command,
          timeoutSeconds: 120,
        },
        response: "Test command result: {result}",
      });
      await writeFile(shellManifestPath, JSON.stringify(shellManifest, null, 2) + "\n", "utf8");

      const proposalJson = JSON.stringify({
        oldText: 'throw new InvalidOperationException("not implemented");',
        newText: "return left + right;",
        testTarget: "Repair.Tests.csproj",
        reason: "The inspected implementation always throws, while the named test requires the sum of its two inputs.",
      });
      const proposal = Buffer.from(proposalJson, "utf8").toString("base64url");
      const confirmations = [];
      host = await startPiRpcHost(
        [
          "bash",
          "read",
          "edit",
          SHELL_TOOL,
          DIAGNOSTICS_TOOL,
          WORKSPACE_TOOL,
          REPAIR_TOOL,
        ].join(","),
        async (request) => {
          assert.equal(request.title, SHELL_CONFIRMATION);
          confirmations.push(request);
          assert.match(request.message, /Shell: bash/);
          assert.match(request.message, /Working directory:/);
          assert.match(request.message, /Timeout: 120 seconds/);
          assert.ok(
            request.message.includes(command),
            "The confirmation must show the exact test command. Message: " + request.message,
          );
          assert.match(request.message, /not sandboxed/i);
          return true;
        },
        toolsDirectory,
      );

      const { workspace, piRpc, getServerOutput } = host;
      await mkdir(join(workspace, "src"), { recursive: true });
      await writeFile(
        join(workspace, "global.json"),
        JSON.stringify({ test: { runner: "Microsoft.Testing.Platform" } }, null, 2),
        "utf8",
      );
      await writeFile(
        join(workspace, "Repair.Tests.csproj"),
        [
          '<Project Sdk="Microsoft.NET.Sdk">',
          "  <PropertyGroup>",
          "    <OutputType>Exe</OutputType>",
          "    <TargetFramework>net11.0</TargetFramework>",
          "    <ImplicitUsings>enable</ImplicitUsings>",
          "    <Nullable>enable</Nullable>",
          "    <IsTestProject>true</IsTestProject>",
          "    <IsPackable>false</IsPackable>",
          "  </PropertyGroup>",
          "  <ItemGroup>",
          '    <PackageReference Include="xunit.v3.mtp-v2" Version="4.0.2" />',
          "  </ItemGroup>",
          "</Project>",
          "",
        ].join("\n"),
        "utf8",
      );
      await writeFile(
        join(workspace, "Tests.cs"),
        [
          "using Sample;",
          "using Xunit;",
          "",
          "namespace Sample.Tests;",
          "",
          "public sealed class MathHelperTests",
          "{",
          "    [Fact]",
          "    public void Add_returns_sum()",
          "    {",
          "        Assert.Equal(5, MathHelper.Add(2, 3));",
          "    }",
          "}",
          "",
        ].join("\n"),
        "utf8",
      );
      await writeFile(
        join(workspace, "src", "MathHelper.cs"),
        [
          "namespace Sample;",
          "",
          "public static class MathHelper",
          "{",
          "    public static int Add(int left, int right)",
          "    {",
          '        throw new InvalidOperationException("not implemented");',
          "    }",
          "}",
          "",
        ].join("\n"),
        "utf8",
      );

      async function submitPrompt(message) {
        const before = await piRpc.command("get_messages");
        const previousMessages = before.data?.messages;
        assert.ok(Array.isArray(previousMessages), "Pi did not return messages before the repair prompt.");
        const messageStart = previousMessages.length;
        const recordStart = piRpc.records.length;
        const settled = piRpc.waitForRecord(
          (record) =>
            record.type === "agent_settled" &&
            piRpc.records.indexOf(record) >= recordStart,
          PI_RUN_TIMEOUT_MS,
        );

        await piRpc.command("prompt", { message });
        await settled;

        if (piRpc.protocolError !== null) {
          throw piRpc.protocolError;
        }

        const response = await piRpc.command("get_messages");
        const messages = response.data?.messages;
        assert.ok(Array.isArray(messages), "Pi did not return messages after the repair prompt.");
        return messages.slice(messageStart);
      }

      const inspectionMessages = await submitPrompt(
        "Run failing tests, then diagnose test failure now, then read diagnosed source file now.",
      );
      const inspectionToolCalls = inspectionMessages
        .filter((message) => message.role === "assistant" && Array.isArray(message.content))
        .flatMap((message) => message.content.filter((part) => part.type === "toolCall"));

      assert.deepEqual(
        inspectionToolCalls.map((call) => call.name),
        [SHELL_TOOL, DIAGNOSTICS_TOOL, WORKSPACE_TOOL],
        "The first turn should run, diagnose, and read the failing source before any repair proposal is applied. Messages: " +
          JSON.stringify(inspectionMessages),
      );

      const findResult = (call, messages) => {
        const result = messages.find(
          (message) => message.role === "toolResult" && message.toolCallId === call.id,
        );
        assert.ok(result, "Pi did not record the result for " + call.name + ".");
        return result;
      };

      const shellCall = inspectionToolCalls[0];
      assert.equal(shellCall.arguments.command, command);
      const shellResult = findResult(shellCall, inspectionMessages);
      assert.equal(shellResult.isError, true);
      const initialReport = JSON.parse(getPiMessageText(shellResult));
      assert.equal(initialReport.status, "failed");
      assert.ok(initialReport.exitCode !== 0);
      assert.match(initialReport.stdout, /MathHelperTests.Add_returns_sum/);

      const diagnosticsResult = findResult(inspectionToolCalls[1], inspectionMessages);
      const diagnosticsReport = JSON.parse(getPiMessageText(diagnosticsResult));
      assert.equal(diagnosticsReport.status, "diagnosed");
      assert.equal(diagnosticsReport.sourceFile, "src/MathHelper.cs");

      const workspaceResult = findResult(inspectionToolCalls[2], inspectionMessages);
      const workspaceReport = JSON.parse(getPiMessageText(workspaceResult));
      assert.equal(workspaceReport.status, "completed");
      assert.equal(workspaceReport.operation, "read");
      assert.equal(workspaceReport.sourceFile, "src/MathHelper.cs");
      assert.match(workspaceReport.output, /not implemented/);

      const repairMessages = await submitPrompt("Apply repair proposal " + proposal);
      const repairCalls = repairMessages
        .filter((message) => message.role === "assistant" && Array.isArray(message.content))
        .flatMap((message) => message.content.filter((part) => part.type === "toolCall"));

      assert.deepEqual(
        repairCalls.map((call) => call.name),
        [REPAIR_TOOL],
        "The follow-up turn should resolve the explicit proposal against the preceding completed source read. Messages: " +
          JSON.stringify(repairMessages),
      );

      const repairCall = repairCalls[0];
      assert.equal(repairCall.arguments.path, "src/MathHelper.cs");
      assert.equal(repairCall.arguments.proposal, proposal);
      const repairResult = findResult(repairCall, repairMessages);
      assert.equal(repairResult.isError, false, getPiMessageText(repairResult));
      const repairReport = JSON.parse(getPiMessageText(repairResult));
      assert.equal(repairReport.status, "verified");
      assert.equal(repairReport.sourceFile, "src/MathHelper.cs");
      assert.equal(repairReport.testTarget, "Repair.Tests.csproj");
      assert.equal(repairReport.editApplied, true);
      assert.equal(repairReport.testStatus, "completed");
      assert.equal(repairReport.exitCode, 0);
      assert.equal(repairReport.truncated, false);
      assert.match(repairReport.output, /passed/i);

      const revisedSource = await readFile(join(workspace, "src", "MathHelper.cs"), "utf8");
      assert.ok(revisedSource.includes("return left + right;"));
      assert.doesNotMatch(revisedSource, /not implemented/);

      assert.equal(
        confirmations.length,
        2,
        "The initial test and the post-edit verification test must each require a fresh approval.",
      );
      assert.ok(confirmations.every(item => item.message.includes(command)));

      console.log(
        "Pi RPC verified an exact inspected repair: one failing .NET test, one native edit, " +
        "a successful read-back, and a separately approved passing test rerun.",
      );
    } catch (error) {
      const message = error instanceof Error ? error.message : String(error);
      throw new Error(
        message +
          "\n\nPi stderr:\n" + (host?.piRpc?.stderr ?? "") +
          "\n\nLattice.Server output:\n" + (host?.getServerOutput?.() ?? ""),
        { cause: error },
      );
    } finally {
      if (host !== null) {
        await host.cleanup();
      }
      await rm(toolsDirectory, { recursive: true, force: true });
    }
  },
);
