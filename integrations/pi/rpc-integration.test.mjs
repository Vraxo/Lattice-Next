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
const PI_EXTENSION = resolve(REPOSITORY_ROOT, "integrations/pi/client-tools.js");
const SAVE_TOOL = "save_generated_program";
const RUN_TOOL = "run_generated_program";
const READ_FILE_TOOL = "read_file";
const EDIT_FILE_TOOL = "edit_file";
const CREATE_FILE_TOOL = "create_file";
const PROCESS_TOOL = "run_command";
const DIAGNOSTICS_TOOL = "test_diagnostics";
const TEST_RESULTS_TOOL = "test_results";
const SAVE_CONFIRMATION = "Save generated program?";
const RUN_CONFIRMATION = "Run generated program?";
const PROCESS_CONFIRMATION = "Run process command?";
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
  "real Pi RPC mode maps the generic process capability to the host native runner",
  { timeout: 180_000 },
  async () => {
    const runner = process.platform === "win32" ? "powershell" : "bash";
    const nativeCommand = process.platform === "win32"
      ? "Write-Output Lattice_process_bridge_ok"
      : "printf Lattice_process_bridge_ok";
    const confirmations = [];
    const { piRpc, cleanup, getServerOutput } = await startPiRpcHost(
      [PROCESS_TOOL, runner].join(","),
      async (request) => {
        assert.equal(request.title, PROCESS_CONFIRMATION);
        confirmations.push(request);
        assert.match(request.message, new RegExp("Command runner: " + runner));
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
      async function submitProcessRequest(command) {
        const before = await piRpc.command("get_messages");
        const previousMessages = before.data?.messages;
        assert.ok(Array.isArray(previousMessages), "Pi did not return messages before the process request.");
        const messageStart = previousMessages.length;
        const recordStart = piRpc.records.length;
        const settled = piRpc.waitForRecord(
          record =>
            record.type === "agent_settled" &&
            piRpc.records.indexOf(record) >= recordStart,
          PI_RUN_TIMEOUT_MS,
        );

        await piRpc.command("prompt", { message: "Run command " + command });
        await settled;

        const response = await piRpc.command("get_messages");
        const messages = response.data?.messages;
        assert.ok(Array.isArray(messages), "Pi did not return process tool messages.");
        const newMessages = messages.slice(messageStart);
        const toolCall = newMessages
          .filter(message => message.role === "assistant" && Array.isArray(message.content))
          .flatMap(message => message.content)
          .find(part => part.type === "toolCall" && part.name === PROCESS_TOOL);
        assert.ok(
          toolCall,
          "The model did not call the generic process capability. Messages: " +
            JSON.stringify(newMessages) +
            "\\nPi stderr: " + piRpc.stderr +
            "\\nLattice.Server output: " + getServerOutput(),
        );
        assert.equal(toolCall.arguments.command, command);
        assert.equal(toolCall.arguments.timeoutSeconds, 120);
        assert.equal(Object.hasOwn(toolCall.arguments, "shell"), false);

        const toolResult = newMessages.find(
          message => message.role === "toolResult" && message.toolCallId === toolCall.id,
        );
        assert.ok(toolResult, "Pi did not record the generic process result.");
        return { toolCall, toolResult };
      }

      const success = await submitProcessRequest(nativeCommand);
      assert.equal(success.toolResult.isError, false, getPiMessageText(success.toolResult));
      const successReport = JSON.parse(getPiMessageText(success.toolResult));
      assert.equal(successReport.status, "completed");
      assert.equal(successReport.exitCode, 0);
      assert.equal(typeof successReport.durationSeconds, "number");
      assert.equal(typeof successReport.workingDirectory, "string");
      assert.notEqual(successReport.workingDirectory, "");
      assert.match(successReport.output, /Lattice_process_bridge_ok/);
      assert.match(successReport.stdout, /Lattice_process_bridge_ok/);
      assert.equal(successReport.truncated, false);
      assert.equal(successReport.fullOutputAvailable, false);

      const failed = await submitProcessRequest("exit 7");
      assert.equal(failed.toolResult.isError, true);
      const failureReport = JSON.parse(getPiMessageText(failed.toolResult));
      assert.equal(failureReport.status, "failed");
      assert.equal(failureReport.exitCode, 7);
      assert.equal(typeof failureReport.durationSeconds, "number");

      assert.equal(confirmations.length, 2, "Every command must request a fresh confirmation.");
      assert.ok(confirmations[0].message.includes(nativeCommand));
      assert.match(confirmations[1].message, /exit 7/);
      assert.ok(confirmations.every(request => request.method === "confirm"));

      console.log(
        "Pi RPC host adapter mapped lattice_process to its native process tool; Lattice exposed only command and timeout, and both outcomes returned through the generic result contract.",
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
    const nativeTools = [READ_FILE_TOOL, EDIT_FILE_TOOL, CREATE_FILE_TOOL, "delete_file", "move_file", "list_directory", "find_files", "search_files", "create_directory", "read", "edit", "grep", "find", "ls"];
    const { workspace, piRpc, cleanup, getServerOutput } = await startPiRpcHost(
      nativeTools.join(","),
      request => ["Create file?", "Create directory?", "Move file?", "Delete file?"].includes(request.title),
    );

    try {
      await writeFile(
        join(workspace, "README.md"),
        "# Workspace fixture\nORIGINAL MARKER\n",
        "utf8",
      );

      async function submitAndGetToolResult(prompt, expectedToolName, expectedFailure = false) {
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
            message.content.some(part => part.type === "toolCall" && part.name === expectedToolName),
        );
        assert.ok(
          assistantToolMessage,
          "Pi did not receive the Lattice workspace function call for: " + prompt +
            "\\nMessages: " + JSON.stringify(messages) +
            "\\nPi stderr: " + piRpc.stderr +
            "\\nLattice.Server output: " + getServerOutput(),
        );

        const toolCall = assistantToolMessage.content.find(
          part => part.type === "toolCall" && part.name === expectedToolName,
        );
        assert.equal(toolCall.name, expectedToolName);

        const toolResult = messages.find(
          message => message.role === "toolResult" && message.toolCallId === toolCall.id,
        );
        assert.ok(toolResult, "Pi did not record the nested native tool result.");
        assert.equal(toolResult.isError, expectedFailure, getPiMessageText(toolResult));

        return { toolCall, toolResult, messages };
      }

      const read = await submitAndGetToolResult("read file README.md", READ_FILE_TOOL);
      assert.equal(read.toolCall.arguments.path, "README.md");
      assert.match(getPiMessageText(read.toolResult), /ORIGINAL MARKER/);

      const edit = await submitAndGetToolResult(
        "edit file README.md replacing ORIGINAL MARKER with REVISED MARKER",
        EDIT_FILE_TOOL,
      );
      assert.equal(edit.toolCall.arguments.path, "README.md");
      assert.equal(edit.toolCall.arguments.oldText, "ORIGINAL MARKER");
      assert.equal(edit.toolCall.arguments.newText, "REVISED MARKER");
      assert.match(getPiMessageText(edit.toolResult), /Successfully replaced 1 block/);

      const reread = await submitAndGetToolResult("read file README.md", READ_FILE_TOOL);
      assert.match(getPiMessageText(reread.toolResult), /REVISED MARKER/);

      const grep = await submitAndGetToolResult(
        "search for REVISED MARKER in README.md",
        "search_files",
      );
      assert.equal(grep.toolCall.arguments.pattern, "REVISED MARKER");
      assert.equal(grep.toolCall.arguments.path, "README.md");
      assert.match(getPiMessageText(grep.toolResult), /REVISED MARKER/);

      const find = await submitAndGetToolResult(
        "find files matching *.md in ./",
        "find_files",
      );
      assert.equal(find.toolCall.arguments.pattern, "*.md");
      assert.equal(find.toolCall.arguments.path, "./");
      assert.match(getPiMessageText(find.toolResult), /README\.md/);

      const list = await submitAndGetToolResult("list files in ./", "list_directory");
      assert.equal(list.toolCall.arguments.path, "./");
      assert.match(getPiMessageText(list.toolResult), /README\.md/);

      const write = await submitAndGetToolResult(
        "create file NOTES.txt with content hello from Lattice",
        CREATE_FILE_TOOL,
      );
      assert.equal(write.toolCall.arguments.path, "NOTES.txt");
      assert.equal(write.toolCall.arguments.content, "hello from Lattice");
      assert.equal(await readFile(join(workspace, "NOTES.txt"), "utf8"), "hello from Lattice");

      const overwrite = await submitAndGetToolResult(
        "create file NOTES.txt with content overwritten",
        CREATE_FILE_TOOL,
        true,
      );
      assert.ok(overwrite.toolResult.isError);
      assert.equal(await readFile(join(workspace, "NOTES.txt"), "utf8"), "hello from Lattice");

      const directory = await submitAndGetToolResult("create directory archive", "create_directory");
      assert.match(getPiMessageText(directory.toolResult), /Created directory archive/);

      const moved = await submitAndGetToolResult(
        "move file NOTES.txt to archive/NOTES.txt",
        "move_file",
      );
      assert.match(getPiMessageText(moved.toolResult), /Moved file to archive/);
      assert.equal(await readFile(join(workspace, "archive", "NOTES.txt"), "utf8"), "hello from Lattice");
      await assert.rejects(readFile(join(workspace, "NOTES.txt"), "utf8"));

      const deleted = await submitAndGetToolResult("delete file archive/NOTES.txt", "delete_file");
      assert.match(getPiMessageText(deleted.toolResult), /Deleted archive/);
      await assert.rejects(readFile(join(workspace, "archive", "NOTES.txt"), "utf8"));

      const missingRead = await submitAndGetToolResult(
        "read file missing.txt",
        READ_FILE_TOOL,
        true,
      );
      assert.match(getPiMessageText(missingRead.toolResult), /"status":"failed"/);
      const finalAssistant = missingRead.messages.findLast(message => message.role === "assistant");
      assert.ok(finalAssistant, "Lattice did not return a final response for the failed workspace operation.");
      assert.match(getPiMessageText(finalAssistant), /workspace operation failed/i);

      assert.equal(piRpc.confirmations.length, 5);
      assert.deepEqual(piRpc.confirmations.map(request => request.title), [
        "Create file?",
        "Create file?",
        "Create directory?",
        "Move file?",
        "Delete file?",
      ]);
      console.log(
        "Pi RPC workspace bridge passed: Lattice invoked focused read, edit, search, find, list, and create-file tools.",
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
  "real Pi RPC mode composes generic process, diagnostics, and workspace capabilities",
  { timeout: 300_000, skip: process.platform === "win32" },
  async () => {
    const toolsDirectory = await mkdtemp(join(tmpdir(), "lattice-host-neutral-tools-"));
    let host = null;

    try {
      for (const toolDirectory of [
        "client-process",
        "client-test-diagnostics",
        "client-test-results",
        "read-file",
        "edit-file",
      ]) {
        const targetDirectory = join(toolsDirectory, toolDirectory);
        await mkdir(targetDirectory, { recursive: true });
        await copyFile(
          join(REPOSITORY_ROOT, "tools", toolDirectory, "tool.json"),
          join(targetDirectory, "tool.json"),
        );
        await writeFile(
          join(targetDirectory, "main.py"),
          "# Client-only capability; the connected host executes this function.\\n",
          "utf8",
        );
      }

      const command =
        'dotnet test --project "Repair.Tests.csproj" --configuration Release --verbosity quiet';
      const confirmations = [];
      host = await startPiRpcHost(
        ["bash", "read", "edit", PROCESS_TOOL, DIAGNOSTICS_TOOL, READ_FILE_TOOL, EDIT_FILE_TOOL].join(","),
        async (request) => {
          assert.equal(request.title, PROCESS_CONFIRMATION);
          confirmations.push(request);
          assert.match(request.message, /Command runner: bash/);
          assert.match(request.message, /Working directory:/);
          assert.match(request.message, /Timeout: 120 seconds/);
          assert.ok(
            request.message.includes(command),
            "Confirmation did not show the exact test command. Message: " + request.message,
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
        assert.ok(Array.isArray(previousMessages), "Pi did not return messages before the prompt.");
        const messageStart = previousMessages.length;
        const recordStart = piRpc.records.length;
        const settled = piRpc.waitForRecord(
          record =>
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
        assert.ok(Array.isArray(messages), "Pi did not return messages after the prompt.");
        const newMessages = messages.slice(messageStart);
        const toolCalls = newMessages
          .filter(message => message.role === "assistant" && Array.isArray(message.content))
          .flatMap(message => message.content.filter(part => part.type === "toolCall"));
        return { messages: newMessages, toolCalls };
      }

      const getResult = (call, messages) => {
        const result = messages.find(
          message => message.role === "toolResult" && message.toolCallId === call.id,
        );
        assert.ok(result, "Pi did not record the result for " + call.name + ".");
        return result;
      };

      const initialRun = await submitPrompt("Run command " + command);
      assert.deepEqual(initialRun.toolCalls.map(call => call.name), [PROCESS_TOOL],
        "The model should use only the generic process capability for the initial test run.");
      const initialCall = initialRun.toolCalls[0];
      assert.deepEqual(initialCall.arguments, { command, timeoutSeconds: 120 });
      const initialResult = getResult(initialCall, initialRun.messages);
      assert.equal(initialResult.isError, true);
      const initialReport = JSON.parse(getPiMessageText(initialResult));
      assert.equal(initialReport.status, "failed");
      assert.ok(initialReport.exitCode !== 0);
      assert.match(initialReport.stdout, /MathHelperTests.Add_returns_sum/);

      const diagnosed = await submitPrompt("Diagnose test failure now");
      assert.deepEqual(diagnosed.toolCalls.map(call => call.name), [DIAGNOSTICS_TOOL],
        "The diagnostics function should consume only the previous process observation.");
      const diagnosticCall = diagnosed.toolCalls[0];
      assert.equal(diagnosticCall.arguments.output, initialReport.stdout);
      assert.equal(diagnosticCall.arguments.status, "failed");
      assert.notEqual(diagnosticCall.arguments.exitCode, 0);
      assert.equal(diagnosticCall.arguments.truncated, false);
      const diagnosticResult = getResult(diagnosticCall, diagnosed.messages);
      const diagnosticReport = JSON.parse(getPiMessageText(diagnosticResult));
      assert.equal(diagnosticReport.status, "diagnosed");
      assert.equal(diagnosticReport.path, "src/MathHelper.cs");
      assert.equal(diagnosticReport.sourceLine, 7);

      const inspected = await submitPrompt("Read previous file now");
      assert.deepEqual(inspected.toolCalls.map(call => call.name), [READ_FILE_TOOL],
        "The workspace read should consume the generic previous path field.");
      const readCall = inspected.toolCalls[0];
            assert.equal(readCall.arguments.path, "src/MathHelper.cs");
      const readResult = getResult(readCall, inspected.messages);
      const readReport = JSON.parse(getPiMessageText(readResult));
      assert.equal(readReport.status, "completed");
      assert.equal(readReport.path, "src/MathHelper.cs");
      assert.match(readReport.output, /not implemented/);

      const oldText = 'throw new InvalidOperationException("not implemented");';
      const newText = "return left + right;";
      const edited = await submitPrompt(
        "Edit file src/MathHelper.cs replacing " + oldText + " with " + newText + ".",
      );
      assert.deepEqual(
        edited.toolCalls.map(call => call.name),
        [EDIT_FILE_TOOL],
        "A model-proposed change should use the ordinary generic workspace edit function. Messages: " +
          JSON.stringify(edited.messages),
      );
      const editCall = edited.toolCalls[0];
            assert.equal(editCall.arguments.path, "src/MathHelper.cs");
      assert.equal(editCall.arguments.oldText, oldText);
      assert.equal(editCall.arguments.newText, newText);
      const editResult = getResult(editCall, edited.messages);
      assert.equal(editResult.isError, false, getPiMessageText(editResult));

      const reread = await submitPrompt("Read file src/MathHelper.cs");
      assert.deepEqual(reread.toolCalls.map(call => call.name), [READ_FILE_TOOL]);
      const rereadCall = reread.toolCalls[0];
            const rereadResult = getResult(rereadCall, reread.messages);
      const rereadReport = JSON.parse(getPiMessageText(rereadResult));
      assert.equal(rereadReport.status, "completed");
      assert.ok(rereadReport.output.includes(newText));
      assert.doesNotMatch(rereadReport.output, /not implemented/);

      const verified = await submitPrompt("Run command " + command);
      assert.deepEqual(verified.toolCalls.map(call => call.name), [PROCESS_TOOL],
        "Test verification should be a separate ordinary process call.");
      const verificationCall = verified.toolCalls[0];
      assert.deepEqual(verificationCall.arguments, { command, timeoutSeconds: 120 });
      const verificationResult = getResult(verificationCall, verified.messages);
      assert.equal(verificationResult.isError, false, getPiMessageText(verificationResult));
      const verificationReport = JSON.parse(getPiMessageText(verificationResult));
      assert.equal(verificationReport.status, "completed");
      assert.equal(verificationReport.exitCode, 0);
      assert.equal(verificationReport.truncated, false);
      assert.match(verificationReport.stdout, /passed/i);

      const revisedSource = await readFile(join(workspace, "src", "MathHelper.cs"), "utf8");
      assert.ok(revisedSource.includes(newText));
      assert.doesNotMatch(revisedSource, /not implemented/);
      assert.equal(confirmations.length, 2, "Only the initial and verification process calls need process approval.");
      assert.ok(confirmations.every(request => request.method === "confirm"));
      assert.ok(confirmations.every(request => request.message.includes(command)));

      console.log(
        "Pi acted only as a host adapter: generic process → diagnostics → workspace read → workspace edit → reread → process calls completed the failing-test repair workflow.",
      );
    } catch (error) {
      const message = error instanceof Error ? error.message : String(error);
      throw new Error(
        message +
          "\\n\\nPi stderr:\\n" + (host?.piRpc?.stderr ?? "") +
          "\\n\\nLattice.Server output:\\n" + (host?.getServerOutput?.() ?? ""),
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
  "real Pi RPC mode assesses a complete test summary through the host-neutral test-results capability",
  { timeout: 180_000 },
  async () => {
    const runner = process.platform === "win32" ? "powershell" : "bash";
    const command = `python -c "print('Passed! - Failed: 0, Passed: 2, Skipped: 0, Total: 2')"`;
    const { piRpc, cleanup, getServerOutput } = await startPiRpcHost(
      [PROCESS_TOOL, TEST_RESULTS_TOOL, runner].join(","),
      async (request) => {
        assert.equal(request.title, PROCESS_CONFIRMATION);
        assert.ok(request.message.includes(command), "The exact test command was not shown for approval.");
        return true;
      },
    );

    try {
      async function submitPrompt(message) {
        const before = await piRpc.command("get_messages");
        const messageStart = before.data?.messages?.length ?? 0;
        const recordStart = piRpc.records.length;
        const settled = piRpc.waitForRecord(
          record =>
            record.type === "agent_settled" &&
            piRpc.records.indexOf(record) >= recordStart,
          PI_RUN_TIMEOUT_MS,
        );

        await piRpc.command("prompt", { message });
        await settled;

        if (piRpc.protocolError !== null) throw piRpc.protocolError;
        const response = await piRpc.command("get_messages");
        const messages = response.data?.messages;
        assert.ok(Array.isArray(messages), "Pi did not return session messages.");
        const newMessages = messages.slice(messageStart);
        const toolCalls = newMessages
          .filter(message => message.role === "assistant" && Array.isArray(message.content))
          .flatMap(message => message.content.filter(part => part.type === "toolCall"));
        return { messages: newMessages, toolCalls };
      }

      const executed = await submitPrompt("Run command " + command);
      assert.deepEqual(executed.toolCalls.map(call => call.name), [PROCESS_TOOL]);
      const processCall = executed.toolCalls[0];
      assert.equal(processCall.arguments.command, command);
      const processResult = executed.messages.find(
        message => message.role === "toolResult" && message.toolCallId === processCall.id,
      );
      assert.ok(processResult, "Pi did not record the process result.");
      const processReport = JSON.parse(getPiMessageText(processResult));
      assert.equal(processReport.status, "completed");
      assert.equal(processReport.exitCode, 0);
      assert.match(processReport.stdout, /Passed! - Failed: 0, Passed: 2, Skipped: 0, Total: 2/);

      const assessed = await submitPrompt("Assess test results for this run");
      assert.deepEqual(assessed.toolCalls.map(call => call.name), [TEST_RESULTS_TOOL]);
      const assessmentCall = assessed.toolCalls[0];
      assert.equal(assessmentCall.arguments.output, processReport.stdout);
      assert.equal(assessmentCall.arguments.status, "completed");
      assert.equal(assessmentCall.arguments.exitCode, 0);
      assert.equal(assessmentCall.arguments.truncated, false);
      const assessmentResult = assessed.messages.find(
        message => message.role === "toolResult" && message.toolCallId === assessmentCall.id,
      );
      assert.ok(assessmentResult, "Pi did not record the test assessment.");
      assert.equal(assessmentResult.isError, false);
      const report = JSON.parse(getPiMessageText(assessmentResult));
      assert.equal(report.status, "passed");
      assert.equal(report.verificationAssessment, "passed");
      assert.equal(report.total, 2);
      assert.equal(report.passed, 2);
      assert.equal(report.failed, 0);
      assert.equal(report.skipped, 0);
      assert.equal(report.goalAssessment, "unverified");

      console.log(
        "The host-neutral test-results function assessed the preceding process output and kept the overall application goal unverified.",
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
