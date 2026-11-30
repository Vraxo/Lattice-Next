# OpenAI-compatible API

Lattice.Server exposes a small OpenAI-compatible API for clients that support the
Chat Completions protocol.

## Endpoints

- `GET /v1/models` lists the `lattice-next` model.
- `POST /v1/chat/completions` submits a conversation and returns an assistant
  message.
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

## Current compatibility boundary

The current adapter supports text messages and Chat Completions response
objects, including SSE framing for streamed requests. It replays user messages
in order into a fresh Lattice session for each request. System and developer
messages are not interpreted as instructions by the current semantic runtime.

Tool definitions are rejected explicitly because the current runtime does not
yet produce OpenAI function/tool calls. Streaming currently emits the completed
Lattice result as an SSE content chunk; it does not stream reasoning or
incremental generation tokens.

This is an API compatibility layer, not a claim that Lattice currently behaves
like a general-purpose language model. Tool calling, richer message roles,
usage accounting, and the Responses API can be added as the runtime gains the
corresponding capabilities.
