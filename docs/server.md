# HTTP server and remote client

`Lattice.Server` hosts the same `ILatticeClient` / `ILatticeSession` behavior used by the in-process frontends. `Lattice.Client.Http` implements that contract over the server API; callers keep ownership of the supplied `HttpClient`.

## Run the server

```sh
dotnet run --project src/Lattice.Server
```

The host uses ASP.NET Core URL configuration. For example:

```sh
dotnet run --project src/Lattice.Server -- --urls http://127.0.0.1:5080
```

By default, requests from loopback addresses are accepted and non-loopback requests are rejected. To permit remote clients, configure `LATTICE_SERVER_API_KEY` with a long random secret and bind the host to the desired interface:

```sh
LATTICE_SERVER_API_KEY="<long-random-secret>" dotnet run --project src/Lattice.Server -- --urls https://0.0.0.0:5080
```

Configure a valid Kestrel HTTPS certificate before exposing the service. Do not send the bearer key over plain HTTP or expose the server directly to an untrusted network. Put it behind a TLS-terminating reverse proxy or configure Kestrel TLS, and apply network-level access controls as appropriate.

## HTTP API

All routes are under `/api`. Requests and responses use JSON; enums are strings.

| Method | Route | Purpose |
|---|---|---|
| POST | `/api/sessions` | Create an isolated session; returns `sessionId`. |
| POST | `/api/sessions/{id}/turns` | Submit `{"input":"..."}`; returns a structured turn and evidence. |
| POST | `/api/sessions/{id}/knowledge-packs` | Load `{"json":"..."}` into that session. |
| GET | `/api/sessions/{id}/status` | Read session counts. |
| DELETE | `/api/sessions/{id}` | Dispose and remove the session. |

Unknown session IDs return 404. When configured, the API key is supplied as an HTTP Bearer token on every request.

## Use the HTTP client

```csharp
using Lattice.Client;
using Lattice.Client.Http;

using var http = new HttpClient
{
    BaseAddress = new Uri("https://lattice.example/")
};

var client = new HttpLatticeClient(http, bearerToken: Environment.GetEnvironmentVariable("LATTICE_SERVER_API_KEY"));
await using ILatticeSession session = await client.CreateSessionAsync();

var turn = await session.SubmitAsync("Fido is a dog. Is Fido a dog?");
```

The session API and result types are the same as the in-process runtime. Session state is held in server memory; sessions are lost when the host stops, and idle-session expiration and durable persistence are not included in this first hosted slice.

## Use the REPL with a remote server

The interactive REPL defaults to the in-process runtime. Select the hosted runtime at startup with:

```sh
dotnet run --project src/Lattice.Repl -- --server http://127.0.0.1:5080
```

Set `LATTICE_SERVER_API_KEY` in the REPL process environment when the server requires bearer-token authentication. The REPL uses the same session contract in either mode; `:load`, `:status`, and ordinary statements/questions operate on the selected session.

External tools, tool permissions, and LM Studio translation remain local to the REPL machine. They are composed by the frontend and are not installed on or executed by the remote server.

The OpenAI-compatible Chat Completions endpoint accepts the standard assistant `tool_calls` history followed by matching `role: "tool"` result messages. A tool result must reference a preceding call ID and a function present in the server's discovered manifest. Accepted results are retained as sourced `ToolObservation` values for the deterministic manifest intent resolver. During chronological conversation replay, explicitly bound fresh string properties can also enter the active objective evaluation when their declared subject is an existing candidate and their attribute is requested by a text-valued objective condition. The evidence retains the tool ID, function name, call ID, retrieval time, and freshness deadline as an `ExternalObservation`; it is not treated as a user assertion or instruction. Numeric bindings can satisfy monetary objective conditions only when the manifest explicitly declares a matching `currencySymbol`; other numeric values can satisfy `AtMost` conditions only when the manifest declares an exact matching `unit`; values are never converted between units. Boolean bindings can satisfy explicit boolean objective conditions when the declared attribute matches and the value is compared by exact equality. The server does not execute the client's function. The server test suite now exercises a complete two-call client round trip: it reads both returned call IDs and arguments, simulates the client's execution, sends both matching tool results with the original assistant tool-call message, and verifies that the next request resolves against the latest observation. This verifies the wire-protocol exchange, not a live third-party client integration.


The endpoint also honors the OpenAI `tool_choice` values `none`, `auto`, and `required`, plus a forced function choice object. Forced choices are honored only when the latest user request resolves to that exact manifest function and the advertised parameter schema is compatible. Because Lattice does not invent arguments or use a model-based selector, an unsatisfied `required` or forced choice returns a clear `400 invalid_request_error` instead of silently returning a normal assistant response or calling a different function.

A single user message may explicitly separate independent requests with semicolons or newlines. Each clause must resolve unambiguously to one advertised manifest intent with a compatible schema; if any clause fails, the endpoint emits no tool calls for the set. It does not split on conjunctions such as `and`. Non-streaming responses return all calls in `assistant.tool_calls`; streaming responses assign each call a stable zero-based `index` and unique call ID. The client may execute these calls concurrently and must return one matching `role: "tool"` result for each call before continuing the conversation. Lattice does not execute them on the client's behalf.