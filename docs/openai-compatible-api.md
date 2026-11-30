# OpenAI-compatible API

Lattice.Server exposes a partial OpenAI-compatible API for clients that support
the Chat Completions protocol.

## Endpoints

- `GET /v1/models` lists the `lattice-next` model.
- `POST /v1/chat/completions` submits a conversation and returns an assistant
  message or a function tool call.
- Set `stream: true` to receive a Server-Sent Events response.

The API uses the same Lattice runtime and session implementation as the native
`/api/sessions` endpoints. It does not introduce a separate reasoning engine.

## Client configuration

Use the server URL as the OpenAI-compatible base URL:

```text
http://localhost:5000/v1
```

Select model `lattice-next`. If `LATTICE_SERVER_API_KEY` is configured, send
that value as a Bearer token. Without a configured key, the server only accepts
loopback connections.

## Tool-call support

The server discovers the same external tool manifests used by the REPL. By
default it looks for a `tools` directory under the current working directory.
Set `LATTICE_TOOLS_DIR` to use another directory.

When a user message matches a phrase declared by a discovered tool's
`intents` manifest, and that tool is also advertised in the request's OpenAI
`tools` array, the server returns a standard assistant `tool_calls` response.
The function name must match the manifest tool ID or name. The arguments come
from the manifest's typed slot bindings. Tool calls can also be returned in
SSE responses, with `finish_reason: "tool_calls"`.

This is deliberately constrained intent matching, not general model-based tool
selection. A tool without manifest intents cannot be selected by this adapter.
The server does not execute the returned function; the OpenAI client remains
responsible for invoking it.

## Current compatibility boundary

The adapter supports text messages, ordinary Chat Completions response objects,
function tool-call response objects, and SSE framing. It replays user messages
in order into a fresh Lattice session for each request. System and developer
messages are not interpreted as instructions by the current semantic runtime.
Tool-result messages are not yet integrated into Lattice reasoning, so a full
multi-turn agent/tool/result loop is not yet supported.

Streaming emits completed Lattice results or complete tool-call objects as SSE
chunks; it does not stream reasoning or incremental generation tokens. Usage
accounting and the Responses API are also not implemented.

This is a compatibility boundary for the capabilities listed above, not a
claim that Lattice currently behaves like a general-purpose language model.
