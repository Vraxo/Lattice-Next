# Tools

Tools are optional capabilities discovered and invoked by the application composition root. Core provides a generic contract and registry; reasoning does not reference individual tool implementations or their providers.

## Core contract

Each `ITool` exposes a `ToolDescriptor` containing a stable ID, display name, description, input descriptors, required permissions, and optional intent definitions. Input descriptors define names, primitive JSON types, descriptions, and whether each input is required.

`ToolRegistry` validates argument objects against descriptors, checks granted permissions, bounds invocation time, contains tool exceptions, and returns sourced observations. The default execution limit is five seconds and the configured limit cannot exceed one minute. A successful `ToolObservation` is evidence attributed to its producer, not a knowledge-base assertion. It is not automatically persisted or used as a premise. The CLI uses a 15-second limit to accommodate network-backed capabilities such as web search.

## Bundled example capabilities

The repository includes four self-contained external capabilities under `tools/`. They are ordinary external processes discovered from their manifests, not tool implementations compiled into `Lattice.Core` or `Lattice.Cli`:

- `calculator`: exact decimal addition, subtraction, multiplication, and division, implemented in Python.
- `unit-converter`: converts length (mm, cm, m, km), mass (mg, g, kg), volume (ml, l), and time (s, min, h), implemented in Python.
- `web-search`: uses DDGS to query public search providers without requiring an account, API key, or user-hosted service; returns timestamped search results with source URLs, domains, and snippets. It requires the `read` permission, which the CLI can remember per tool.\n- `web-page-fetch`: retrieves bounded text from public HTML/plain-text pages with URL, DNS/IP, redirect, content-type, and size checks. It requires the `read` permission.

All four use the same manifest, stdio protocol, generic registry, permission checks, and execution limits as community tools. The calculator and unit converter use only the Python standard library. Web search uses the pinned `ddgs` dependency listed in `tools/web-search/requirements.txt`; it queries public search-provider pages through the library's automatic backend selection, so no API key or user-hosted service is needed. Public providers may rate-limit or block automated requests, and search results are not guaranteed to be available at all times. Install the dependency once with `python -m pip install -r tools/web-search/requirements.txt` from the repository root. The bundled examples require Python 3 with a `python` executable on `PATH`; Lattice Core and the stdio provider do not depend on Python.

## Client-executed function contracts

The separate `client-tools/` directory contains function descriptors advertised by `Lattice.Server` and executed by the connected client. These descriptors are not `ITool` implementations and are never passed to `ToolRegistry` or the stdio process runner.

A client-tool directory contains only a `tool.json` descriptor. It has no `command`, `arguments`, `main.py`, or executable entry point. The server's `ClientToolProvider` parses these manifests into `ToolDescriptor` values; the server combines those descriptors with external-tool descriptors when building the model-facing function registry. The client performs the operation through its own workspace, process, permission, and approval APIs, then returns the result through the ordinary tool-result protocol.

Set `LATTICE_CLIENT_TOOLS_DIR` to override the default `./client-tools` root. `LATTICE_TOOLS_DIR` continues to configure executable external tools only. The stdio provider rejects client contracts rather than silently skipping or executing them.

## External process provider

The separate `Lattice.Tooling.Stdio` project adapts external processes to the Core contract. Core has no dependency on this provider, process APIs, a transport, or any particular implementation language.

The REPL discovers tools one directory level below the repository/application `tools` directory by default. It checks the current working directory first, then searches upward from the executable location. Set `LATTICE_TOOLS_DIR` to use another root. Each tool directory contains a `tool.json` manifest. Directories without a manifest are ignored. Discovery parses and validates metadata only; it never starts the declared command. Invalid manifests fail discovery as a whole instead of silently loading a partial set.

Example manifest:

```json
{
  "protocolVersion": 1,
  "id": "example.echo",
  "name": "Echo",
  "description": "Returns the supplied text.",
  "command": "python",
  "arguments": ["main.py"],
  "inputs": [
    {
      "name": "text",
      "description": "Text to return.",
      "type": "string",
      "required": true
    }
  ],
  "permissions": [],
  "observationBindings": [
    {
      "property": "temperature",
      "subject": "outdoor-weather",
      "attribute": "temperature-celsius",
      "type": "number",
      "freshnessSeconds": 900
    }
  ],
  "intents": [
    {
      "pattern": "echo {text:text}",
      "arguments": {
        "text": "$text"
      },
      "response": "Echoed: {result}."
    }
  ]
}
```

The command may be any executable available on the host. Fixed command arguments are passed as individual process arguments, without a shell. Relative executable paths must stay inside their tool directory.

### Declarative intent patterns

The optional `intents` array declares which constrained phrases select a tool. Each entry has:

- `pattern`: an exact sequence of literal tokens and typed placeholders such as `{value:number}`.
- `arguments`: the tool input values. A string beginning with `$` refers to a captured slot; `$previous` refers to the latest successful numeric observation. Other strings, numbers, and booleans are literal constants.
- `response`: a response template containing one or more tool argument names and `{result}`.
- `responseCases`: optional bounded outcome-specific response templates. Each case has a `when` object with one to eight exact top-level scalar property/value conditions and a `response` template. A manifest may declare at most 16 cases per intent. Conditions compare JSON strings, number text, and lowercase boolean text exactly; nested objects and arrays do not match. The uniquely most-specific matching case is selected. Equal-specificity ambiguity, malformed or oversized observation JSON, duplicate queried properties, or no match uses the default `response`.

Slot types are `number` (invariant decimal), `word` (letters only), and `text` (one or more non-whitespace tokens). Matching is case-insensitive; punctuation at token edges is ignored. Optional literal phrase groups use square brackets, for example `[please do]`; each group may be omitted or included once. Slots inside optional groups are not supported. `text` captures one or more tokens, while `number` and `word` remain single-token slots. A pattern may contain at most 64 parts and eight optional groups. Input is limited to 256 tokens. If a multiword capture has more than one equally preferred valid boundary, the match is rejected instead of guessed. A manifest is rejected when a slot reference, binding type, required input, or response placeholder is invalid.

For example, the declaration above matches `Echo lattice.`, binds the single word to the `text` input, invokes the tool, and formats its returned value as `Echoed: lattice.`. A tool author can add or change these phrases by editing only the manifest.

A pattern may bind an argument to `$previous` to refer to the latest numeric tool observation. This also enables bounded chains: text separated by `then` must match one declared pattern per step, and each subsequent step must bind at least one input to `$previous`. The complete chain is validated before its first invocation and contains at most eight steps. Follow-up segments may resolve against any discovered tool manifest, but each must explicitly consume the previous successful numeric observation through `$previous`; a step that cannot be resolved uniquely is rejected before the first invocation. The next tool's arguments are bound only when the preceding observation arrives, and a non-numeric or otherwise unusable result stops the chain. This permits reusable sequences such as converting a quantity and then calculating with the converted value without hardcoding a tool-specific route. Results remain temporary observations, not knowledge-base facts. These declarations are deterministic phrase matching, not unrestricted English understanding.

### JSON-lines protocol version 1

Each invocation starts one process. Lattice writes exactly one JSON object followed by a newline to standard input, closes standard input, and expects exactly one JSON response line on standard output. Diagnostics belong on standard error.

Request:

```json
{
  "protocolVersion": 1,
  "requestId": "correlation-id",
  "operation": "execute",
  "arguments": {
    "text": "hello"
  }
}
```

Successful response:

```json
{
  "protocolVersion": 1,
  "requestId": "correlation-id",
  "success": true,
  "result": {
    "text": "hello"
  }
}
```

Failed response:

```json
{
  "protocolVersion": 1,
  "requestId": "correlation-id",
  "success": false,
  "error": "A human-readable failure."
}
```

The response must echo the protocol version and request ID. The `result` may be any JSON value. Lattice preserves it as JSON in the resulting sourced observation and does not infer facts from it. Numeric results are represented as JSON numbers so subsequent numeric intents can use the observation directly.

Response cases are evaluated against a bounded JSON object observation (16 KiB maximum, depth 4). They select only the final response text. The matched values are not interpreted as predicates, promoted to trusted facts, or passed to symbolic reasoning.

A manifest may optionally declare `observationBindings`. Each binding maps one exact top-level result property to a fixed semantic `subject`, `attribute`, and primitive `type` (`string`, `number`, or `boolean`). Manifest intent arguments may also reference a fixed, typed field from the immediately preceding structured tool result using `$previous.stdout`, `$previous.stderr`, `$previous.output`, `$previous.status`, `$previous.exitCode`, `$previous.durationSeconds`, `$previous.truncated`, or `$previous.path`; the legacy numeric `$previous` reference remains supported. These selectors are an explicit allowlist, require an exact top-level primitive with the declared type, and retain the source tool ID, call ID, and function name on the resulting intent. The `path` selector is a generic workspace-relative path value and rejects absolute paths, traversal segments, drive prefixes, and control characters. It does not depend on a particular tool ID, host, or agent; the receiving workspace capability remains responsible for canonical path and symlink validation. Arbitrary property paths and nested JSON traversal are not supported. Structured evidence parsing is bounded to 24 KiB of JSON, 32 flat properties, 128-character property names, and 20 KiB per string value. `freshnessSeconds` is optional (default 300; maximum 604800). Duplicate property bindings, unknown binding fields, unsupported types, and invalid freshness windows reject the manifest. The result must be a bounded flat JSON object, and every declared property must be present with the declared JSON type. Successful projection retains the tool/call/function provenance and retrieval/freshness timestamps. This is still observation evidence—not a knowledge-base write, verified assertion, instruction, or reasoning premise. The mapping is an explicit declaration by the tool author; Lattice never infers semantic meaning from a JSON property name.

The configured tool directory is a trust boundary. Invoking a discovered command runs it with the current user's OS permissions; process separation is not a security sandbox. Lattice enforces descriptor permission gates, execution timeouts, and process termination, but these gates do not restrict what the child process can access at the OS level. The CLI grants no tool permissions by default. Before a tool first runs, it asks whether to always allow the declared permissions for that tool, allow them for the current session, or deny the request. Remembered approvals are stored per tool ID in `lattice.config.json` and can be inspected or revoked with `:permissions`. For non-interactive runs, set `LATTICE_TOOL_PERMISSIONS` to `read`, `write`, or `read,write` to apply a global pre-grant.

## Current invocation surface

- `:tools` lists the registered capabilities and their input descriptors.
- `:tool calculator {"left":12,"operation":"multiply","right":3}` invokes the bundled external calculator when discovered.
- `:tool unit-converter {"value":150,"from":"cm","to":"m"}` invokes the bundled external unit converter when discovered.
- `:tool <id> <arguments-json>` explicitly invokes any registered capability for diagnostics.
- `What is 12 multiplied by 3?` selects the calculator from ordinary language when its manifest is discovered.
- `Convert 150 cm to meters.` selects the unit converter when its manifest is discovered.
- `Search the web for Lattice symbolic reasoning.` selects `web-search` when its manifest is discovered; the CLI asks for `read` permission before its first invocation.
- `Multiply that by 5.` resolves the latest numeric tool observation and invokes the calculator again.

The generic intent resolver creates recognizers from discovered manifest declarations; it does not contain a switch over tool IDs or domains. The bundled calculator and unit converter declare their supported arithmetic and conversion phrases in their own manifests; web search declares its search phrases in its manifest. A new tool can declare its own phrases without a matching C# recognizer. Tool observations are kept in session conversation context, and numeric follow-ups may refer to the latest observation. They remain separate from accepted facts and rules. External tools are discovered at CLI startup but are started only when selected and invoked. Durable observation storage and automatic knowledge promotion are not implemented.

### Using explicitly bound observations in objective evaluation

Fresh, explicitly bound string properties can be supplied to the active objective during OpenAI-compatible conversation replay. A binding is accepted only when its subject is already a known candidate, its attribute is used by the active objective, and the objective expects a text value for that attribute. The observation is retained as an external source with tool ID, function name, call ID, retrieval time, and freshness deadline. It is not converted into a user assertion or a symbolic fact.

Number bindings can satisfy an active monetary objective only when the manifest explicitly supplies `currencySymbol`, the subject is a known candidate, the attribute matches the objective, and every matching condition expects money in that exact currency. For example, a numeric `price` binding may declare `currencySymbol: "$"`; the runtime creates an `ObjectiveMoneyValue` while preserving tool/call/function provenance and freshness. A missing or mismatched currency is rejected. Boolean bindings can satisfy explicit `must be <attribute>` / `must not be <attribute>` objective requirements using exact boolean equality; no truthiness or text coercion is applied. Other numeric units can be declared with `unit` metadata and satisfy matching `AtMost` objective conditions only when the unit string matches exactly. Values are not converted between units; missing or mismatched units are rejected.

For example, a battery-life binding can declare `"type": "number"` and `"unit": "hours"`. A candidate value of `8 hours` satisfies an objective limit of `10 hours`; the same numeric value declared in `minutes` is rejected. Currency bindings use `currencySymbol` instead, and a binding cannot declare both metadata fields. Unmatched, stale, or unsupported observations are ignored rather than promoted.
