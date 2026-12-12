# OpenAI-compatible API

`Lattice.Server` exposes a deliberately partial OpenAI Chat Completions API. It is suitable for clients that can use a custom OpenAI-compatible endpoint, including compatible agent harnesses, but it is **not a general-purpose language model**.

## Start the server

From the repository root:

```powershell
dotnet run --project src/Lattice.Server -- --urls http://127.0.0.1:5000
```

The server discovers all tool manifests from the single `tools/` catalogue, relative to its current working directory. Set `LATTICE_TOOLS_DIR` to override that root. Process manifests declare `command`; client-executed manifests omit it.

The endpoints are:

- `GET /v1/models` lists the `lattice-next` model.
- `POST /v1/chat/completions` accepts Chat Completions requests.
- `stream: true` returns Server-Sent Events.

Use the server URL as the OpenAI-compatible base URL, including `/v1`:

```text
http://127.0.0.1:5000/v1
```

Without `LATTICE_SERVER_API_KEY`, the server accepts loopback connections only. If a key is configured, every request must include it as an HTTP Bearer token. Use HTTPS for non-loopback connections; never send the key over plain HTTP.

## Configure a client

Configure any OpenAI Chat Completions-compatible client with this base URL:

```text
http://127.0.0.1:5000/v1
```

Select the model ID `lattice-next`. The endpoint is a protocol-compatible runtime, not a language model; it does not provide general-purpose natural-language generation.

Without `LATTICE_SERVER_API_KEY`, the server accepts loopback connections only. If a key is configured, send it as an HTTP Bearer token. Use HTTPS for non-loopback connections.

## Client-executed tool contracts

Client-executed functions live alongside process tools under `tools/`. Each client-executed tool folder contains a `tool.json` descriptor only: no `command`, `arguments`, `main.py`, or executable entry point. The server's client-tool provider parses descriptors without creating an `ITool`; it combines them with external-tool descriptors for function advertisement and intent resolution. The server never executes client functions. The connected client receives a function call, performs the operation with its own capabilities and approval policy, then returns the tool result.

These function contracts are host-neutral:

- `run_command` accepts a command and optional timeout. The client chooses its process runner and approval policy.
- Workspace functions are exposed individually: `read_file`, `create_file`, `edit_file`, `delete_file`, `move_file`, `list_directory`, `find_files`, `search_files`, and `create_directory`. The client maps each to its own workspace APIs and permissions.
- `test_diagnostics` consumes the previous process result and can return one unambiguous workspace-relative `path` for a failing .NET test.
- `test_results` consumes the previous process result and can assess a complete, unambiguous .NET test summary, returning counts and a test-criterion assessment without claiming that the whole application goal is verified.

A client can implement these functions with native APIs, an external tool server, or another agent harness. Lattice Core and the server do not know which implementation is used. A client adapter may translate these generic function calls to its own native process, workspace, and approval APIs. Lattice does not require or identify any particular client.

## Client-executed capabilities

### Save supported generated programs

The `save_generated_program` and `run_generated_program` functions are host-neutral client capabilities. `Lattice.Server` advertises their descriptors from `tools/`, but it does not save files or execute programs. Any connected OpenAI tool-calling client can implement them using its own workspace, process, and approval APIs. A client adapter implements these operations using its own workspace, process, and approval APIs. Lattice only advertises the generic function contract and consumes the returned observation.

For supported Python requests such as `Write Pong in Python.`, Lattice resolves the matching manifest intent and returns a `save_generated_program` function call. The manifest uses explicit language-specific patterns; requests such as `Write a poem in English.` do not match this save capability. The client implementation calls the Lattice session API to obtain its structured generated artifact, asks the user to approve the save, and writes the artifact as a new file in the current workspace root. A client adapter should use the artifact's suggested filename and exclusive creation; it should not overwrite existing files. The function result is returned to Lattice through the ordinary OpenAI tool-result round trip, so Lattice's final response reflects the client-reported result.

### Run newly generated programs

The `run_generated_program` client-executed function matches explicit `run {subject} in python` and `run {subject} in javascript` requests. Lattice's embedded sequence-generation route selects the Python or JavaScript pack from the requested language and returns a structured artifact. A client saves that artifact after approval, then asks separately before running it with `python` or `node` (without a shell) in its workspace root. The client adapter implements those operations with its native process and workspace APIs. Execution has a 120-second runtime limit and captures at most 2 KiB each from stdout and stderr. It does not install dependencies or create a sandbox.

The client confirmation warns that generated code executes with the current user's operating-system permissions and can access local files and the network. A user who declines execution keeps the saved file but no program is started. Before asking to run the saved file, the extension checks Python with the standard-library AST parser or JavaScript with `node --check`; neither check executes the program. It then performs best-effort static module inspection: Python imports are read from the AST and checked with `importlib.util.find_spec`, while JavaScript literal `import`, re-export, and `require()` references are scanned and checked with Node's module resolver. Conditional and dynamic references may be missed, the JavaScript scan may produce false positives, and a resolvable module may still fail when used. The checker never imports generated code and never installs dependencies. Unresolved names are shown before execution approval and returned as sourced observations.

When the user explicitly adds `and verify stdout equals "…"` to a run request, the manifest passes the expected output as a separate optional argument. After a successful, non-truncated process exit, the client implementation compares stdout exactly, ignoring one trailing line ending. Quote expected strings containing punctuation so the intent matcher preserves those characters. The report contains a separate `acceptanceAssessment` (`passed`, `failed`, `not-evaluated`, or `not-requested`) and the criterion details. A failed expected-output check is returned as a tool error. Passing this one output criterion does not mark the overall application goal verified.

The runner returns a flat JSON report containing syntax status, import-inspection status, discovered and unresolved import names, process status, exit code when available, stdout, stderr, truncation flags, and duration. A client adapter may add a deterministic process-level assessment with `processOutcome`, `goalAssessment`, `nextAction`, and `outcomeExplanation`. For example, a syntax error yields `repair-syntax`; exit code 0 becomes `process-succeeded`, but `goalAssessment` remains `unverified` and the next action is `verify-application-behavior`. A non-zero exit suggests inspecting the process error; timeouts, output limits, launch errors, cancellation, and declined execution have separate bounded outcomes. Lattice retains these fields as freshness-bounded external observations; they remain sourced evidence, not trusted facts or rules.

This adds a cautious process-level decision, not a general goal evaluator: it cannot establish that a GUI or application behaved correctly, choose a repair, install dependencies, or run a test suite. Those require explicit acceptance checks and separately approved client actions. Automated tests cover the classifier and simulated server result handling; host-specific adapter behavior is tested separately by each adapter.

A basic text smoke test is:

```text
Fido is a dog. Is Fido a dog?
```

The supported controlled-language path stores the fact and answers the question. A client's system/developer prompt is not interpreted as instructions by Lattice, so this does not turn Lattice into a coding agent or make it follow the client's normal agent prompt.

Function calling is narrower. Lattice discovers its own declarative tool manifests; a function is eligible only when:

1. The server has a matching manifest with a supported intent pattern.
2. The client advertises a function whose name matches that manifest's ID or name.
3. The user's latest message resolves unambiguously to that manifest intent and its arguments match the advertised schema.

A client's native tools are not automatically equivalent to Lattice's manifest tools. A tool such as `read` or `bash` will not become callable merely because the client advertises it; Lattice needs a corresponding manifest and a deterministic intent that can produce its arguments. The client can implement the matching generic function using its own APIs.

For a matching function, Lattice returns standard `assistant.tool_calls` entries with unique call IDs and `finish_reason: "tool_calls"`. The client executes the function on its side and returns each result as a `role: "tool"` message with the matching `tool_call_id`. The server validates that the call preceded the result, that the function exists in its manifest registry, and that an optional result `name` matches the function. It also checks that the returned function name and arguments match the deterministic manifest intent resolved from the original user request. Once the result is present, Lattice formats it using that intent's declared response template and returns a normal assistant answer. An intent may declare bounded `responseCases` that select a more specific final response from exact top-level scalar fields in the JSON tool result. The resolver prefers the uniquely most-specific matching case; ambiguous, malformed, oversized, or unmatched observations use the default response. For example, the run manifest distinguishes a normal process exit from an explicit stdout acceptance pass or failure. These response cases format sourced tool output only; they do not create facts, modify symbolic reasoning, or mark broader application behavior verified. If the request contains a supported bounded `then` chain, Lattice can use a successful numeric result as the next step's `$previous` value and emit another function call. Each step may resolve to a different discovered manifest tool; the client executes the call and returns its result before Lattice resolves the next step. The complete chain is checked for unique matches before the first invocation, is limited to eight steps, and stops if a result is not a usable numeric observation. These are manifest-declared continuations, not unrestricted dynamic planning. Results are retained as sourced observations; explicitly configured manifest bindings can project supported result properties into freshness-bounded semantic observation evidence. The server never executes the client's function.

The endpoint also supports `tool_choice` values `none`, `auto`, and `required`, plus forced function choices. An unsatisfied `required` or forced choice returns `400 invalid_request_error` rather than inventing arguments or selecting another function.

## Multi-turn and streaming behavior

Each Chat Completions request creates a fresh Lattice session and replays the supplied conversation in order. User messages rebuild the supported conversational state; matching tool results are retained as ordered observations and can drive deterministic manifest follow-ups. This means the client must keep and resend the relevant history. If a client compacts or drops earlier messages, facts or observations that existed only in that history may no longer be available.

A user message can explicitly separate independent requests with semicolons or newlines. Each clause must independently resolve to one advertised manifest intent. If any clause is unresolved or ambiguous, Lattice emits no calls for the set. It deliberately does not split conjunctions such as `and`.

Successful assistant responses include a separate `reasoning_content` field containing a deterministic execution trace for the **latest user turn only**, while `content` remains the user-facing answer. Earlier user messages are still replayed to rebuild the session state, but their trace entries are not repeated in each new response. For example, a fact stored in an earlier turn remains available as evidence for a later question; the later response reports the evidence evaluation without replaying the old `Stored fact: dog(fido)` acknowledgement. It is not a private chain-of-thought transcript and does not expose unrecorded internal deliberation.

Streaming emits the same trace in a `reasoning_content` delta before the final `content` delta, using the OpenAI-compatible SSE shape; client rendering of the trace is client-specific. Tool-call responses also include a short trace identifying the resolved manifest function(s). Streamed tool calls include stable zero-based indexes and unique call IDs. Token usage is not reported. The Responses API, image input, model-generated natural-language reasoning, and general-purpose natural-language generation are not implemented.

## Compatibility status

The automated TestServer suite verifies client-side tool-result handling: it reads emitted call IDs and arguments, simulates client execution, sends the original assistant tool-call message plus matching tool results, and verifies that Lattice returns the manifest-formatted assistant answer. It also covers a declared multi-step calculator chain across successive tool calls and observations. These tests exercise the complete protocol logic in the server harness, but the client execution itself is simulated.

The optional host-specific adapter has its own integration tests, maintained outside Lattice Core, Runtime, Server, and the generic tool manifests. Those tests verify that the adapter translates generic function calls into its host's native APIs and returns the resulting observations through the standard tool-result protocol. They do not change the generic server contract or make the host a dependency of Lattice.

This is a compatibility boundary for the capabilities listed above, not a claim that Lattice currently behaves like a general-purpose language model.

## Evidence-backed acceptance criteria

A client may attach an optional `lattice` object to a Chat Completions request:

```json
{
  "lattice": {
    "criteria": [
      {
        "id": "tests-pass",
        "description": "The requested test suite passes.",
        "isRequired": true
      }
    ],
    "mappings": [
      {
        "criterionId": "tests-pass",
        "toolId": "test_results",
        "attributeName": "verification-assessment",
        "satisfiedValue": { "kind": "String", "text": "passed" },
        "failedValue": { "kind": "String", "text": "failed" },
        "partialValue": { "kind": "String", "text": "partial" }
      }
    ]
  }
}
```

Repeat this metadata on the tool-result request that completes the current tool-call
round trip. Lattice returns `acceptance_criteria` on the assistant message (or in the
final streaming delta). It contains the aggregate goal status and each criterion's
status and evidence provenance. Only observations returned after the latest user
message in that request are considered for this assessment; older conversation results
are not silently refreshed or reused.

Caller-supplied criteria and mappings remain supported. They are no longer required
for the program types whose criteria Lattice can derive from typed semantic requirements:
after a successful generation request, the response also includes those derived criteria,
their source provenance, and the outstanding verification plan. Generation itself creates
no evidence, so derived criteria remain unverified until compatible verifier observations
or explicit mapped observations arrive. A passing test result can satisfy only a compatible,
exactly associated test criterion; it cannot satisfy unrelated launch, rendering, or
interaction criteria.
