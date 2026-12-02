import { withFileMutationQueue } from "@earendil-works/pi-coding-agent";
import { Type } from "typebox";
import { open, unlink } from "node:fs/promises";
import { basename, dirname, resolve } from "node:path";

const DEFAULT_SERVER_URL = "http://127.0.0.1:5000";
const MAX_SOURCE_BYTES = 1024 * 1024;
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
      ...(apiKey ? { authorization: `Bearer ${apiKey}` } : {}),
    },
  };
}

async function requestJson(baseUrl, headers, path, options, signal) {
  const response = await fetch(`${baseUrl}${path}`, {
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
      throw new Error(`Lattice server returned invalid JSON (HTTP ${response.status}).`);
    }
  }

  if (!response.ok) {
    const message = payload?.error?.message ?? payload?.title ?? `HTTP ${response.status}`;
    throw new Error(`Lattice server request failed: ${message}`);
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
    const request = `Write ${subject.trim()} in ${language.trim()}.`;
    const turn = await requestJson(
      baseUrl,
      headers,
      `/api/sessions/${encodeURIComponent(created.sessionId)}/turns`,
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
    await fetch(`${baseUrl}/api/sessions/${encodeURIComponent(created.sessionId)}`, {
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
      "Ask Lattice to generate a supported program and save its exact source as a new file in the current Pi workspace. Requires interactive user approval. Uses only Lattice's suggested filename, saves in the workspace root, and never overwrites an existing file.",
    promptSnippet: "Generate supported source with Lattice and save it after user approval.",
    promptGuidelines: [
      "Use lattice_save_generated_program when the user asks to write, create, generate, build, or make a program in a named programming language and wants the result saved as a file.",
      "lattice_save_generated_program only supports tasks for which Lattice has structured generation knowledge. It asks for approval before writing and refuses to overwrite an existing file.",
    ],
    parameters: Type.Object({
      subject: Type.String({ description: "What program or artifact to generate, for example Pong." }),
      language: Type.String({ description: "Target programming language, for example Python." }),
    }),
    annotations: {
      readOnlyHint: false,
      destructiveHint: true,
      openWorldHint: false,
    },
    async execute(_toolCallId, params, signal, _onUpdate, ctx) {
      try {
        if (signal?.aborted) {
          return {
            content: [{ type: "text", text: "Cancelled; no file was written." }],
            details: { status: "cancelled" },
          };
        }

        const artifact = await generateArtifact(params.subject, params.language, signal);
        const { fileName, sizeBytes } = validateArtifact(artifact, params.language);
        const workspace = resolve(ctx.cwd);
        const targetPath = resolve(workspace, fileName);

        if (dirname(targetPath) !== workspace || basename(targetPath) !== fileName) {
          return errorResult("The generated filename is outside the workspace root.");
        }

        if (!ctx.hasUI) {
          return errorResult(
            "Saving requires interactive approval. Run Pi in TUI or RPC mode and retry.",
            { fileName },
          );
        }

        const approved = await ctx.ui.confirm(
          "Save generated program?",
          `Save ${fileName} in ${workspace}? Existing files are never overwritten.`,
        );

        if (!approved) {
          return {
            content: [{ type: "text", text: "Save cancelled by the user; no file was written." }],
            details: { status: "cancelled", fileName },
          };
        }

        if (signal?.aborted) {
          return {
            content: [{ type: "text", text: "Cancelled; no file was written." }],
            details: { status: "cancelled", fileName },
          };
        }

        await writeNewFile(targetPath, artifact.content);

        return {
          content: [{ type: "text", text: `Saved ${fileName}` }],
          details: {
            status: "saved",
            fileName,
            language: artifact.language,
            sizeBytes,
          },
        };
      } catch (error) {
        const message = error instanceof Error ? error.message : "The generated program could not be saved.";
        return errorResult(message);
      }
    },
  });
}
