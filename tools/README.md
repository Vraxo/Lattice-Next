# External tools

Place each external capability in its own direct subdirectory:

```text
tools/
  README.md
  calculator/
    tool.json
    main.py
  unit-converter/
    tool.json
    main.py
  web-search/
    tool.json
    main.py
    requirements.txt
    test_main.py
  web-page-fetch/
    tool.json
    main.py
    test_main.py
    README.md
  pi-generated-program/
    tool.json
    main.py
    test_main.py
  pi-run-generated-program/
    tool.json
    main.py
    test_main.py
  pi-workspace/
    tool.json
    main.py
  pi-test-diagnostics/
    tool.json
    main.py
  pi-repair/
    tool.json
    main.py
  pi-shell/
    tool.json
    main.py
  example-tool/
    tool.json
    main.py
```

Lattice reads tool manifests when the host starts. It does not execute tools during discovery. A tool starts only when selected and invoked. The default discovery root is `./tools`, relative to the CLI's working directory. Set `LATTICE_TOOLS_DIR` to use another root. Manifests may declare `"clientOnly": true`: local CLI discovery skips these capabilities, while `Lattice.Server` includes them in its OpenAI function catalogue. The server still never executes a client-only tool; the connected client must provide a matching function implementation.

## Bundled examples

The calculator and unit converter are ordinary external tools, not C# implementations compiled into Core or the CLI. Their Python source and manifests live in this directory and use only Python's standard library:

- `calculator`: exact decimal addition, subtraction, multiplication, and division.
- `unit-converter`: length (mm, cm, m, km), mass (mg, g, kg), volume (ml, l), and time (s, min, h).
- `web-search`: timestamped result titles, source URLs, domains, and snippets from public search providers through DDGS, with no account, API key, or user-hosted service.
- `web-page-fetch`: bounded extraction of public HTML/plain-text pages with URL, retrieval time, DNS/IP, redirect, content-type, and size checks.

To use these bundled examples, install Python 3 and make its `python` command available on `PATH`. The calculator, unit converter, and page fetcher have no pip dependencies. Install the web-search dependency once from the repository root with `python -m pip install -r tools/web-search/requirements.txt`. Web search uses public search pages and may be rate-limited or temporarily unavailable; it does not require an API key or a separate search server.

The `pi-shell` manifest exposes a separate client-only command capability. The Pi extension delegates to Pi's native `bash` or `powershell` tool; it does not spawn processes itself. Every command requires a fresh confirmation that shows the exact command, workspace directory, and timeout. Timeouts default to 120 seconds and are capped at 300 seconds; use `Run shell command with timeout 240 seconds dotnet test` to set a different whole-second timeout within that range. Returned output is capped at 20 KiB. Non-zero exit codes are returned as failed tool results. The command inherits the user's OS permissions and network access and is not sandboxed. If the requested shell is not callable in the current Pi session, the bridge fails closed without falling back to another shell.

The `pi-test-diagnostics` manifest exposes a read-only Pi-side parser for bounded .NET test output. It consumes only the immediately preceding typed `stdout`, `status`, `exitCode`, and `truncated` fields, and proceeds only for a failed process with a non-zero exit and complete output. It reports a source path only for one failing test with a stack-trace location that resolves inside the current workspace, and never executes or follows log text. The diagnosed relative path can feed the `pi-workspace` native read operation through `$previous.sourceFile`. Multiple failures, oversized output, missing source locations, and paths outside the workspace (including symlink escapes) stop the chain. Its placeholder stdio entry fails closed; only the matching Pi extension executes the diagnostic tool.

The `pi-repair` manifest exposes a narrowly bounded exact-patch workflow. It accepts a canonical base64url token encoding one JSON proposal with exactly `oldText`, `newText`, `testTarget`, and `reason`, bound to the source path returned by the immediately preceding completed, non-truncated native workspace read. The token keeps the proposal within LCE's bounded intent grammar; the extension decodes it and validates the four fields before acting. The extension rereads the file, requires `oldText` to occur exactly once, delegates the edit to Pi's native `edit` tool, and verifies the replacement with another native read. It accepts only an existing in-workspace `.csproj` or `.slnx` target, then reuses the same one-time shell confirmation flow as `lattice_pi_shell` to run that target's Release tests through Pi's native bash tool using `dotnet test --project` or `dotnet test --solution`. The workspace must opt into the Microsoft.Testing.Platform runner in `global.json` for MTP v2 projects. It reports verification only for a complete zero-exit result containing passed-test evidence. The exact patch proposal must be supplied by the user or a capable connected Pi code model; the deterministic Lattice resolver does not invent code fixes from failure output. The placeholder stdio entry fails closed; only the matching Pi extension executes this workflow.

The `pi-workspace` manifest is another client-only capability. The Pi extension exposes Lattice's bounded workspace operations through Pi's native `read`, `write`, `edit`, `grep`, `find`, and `ls` tools. The extension calls these with Pi's nested-tool API, so Pi performs the original argument validation and tool execution; Lattice never reads or writes local paths on the server. Supported natural-language forms are declared in the manifest (for example, `read file README.md`, `search for TODO in src`, and `edit file README.md replacing old text with new text`). The current intent grammar is deliberately narrow; it is not a general-purpose autonomous coding planner. File writes and edits use Pi's ordinary tool permissions and current workspace. Shell commands are not exposed by this bridge. Write/edit phrase captures are currently single-line. Serialized nested arguments are capped at 7 KiB and returned text at 24 KiB; image bytes are not forwarded.

The `pi-generated-program` and `pi-run-generated-program` manifests are client-only capabilities. They let the HTTP server advertise functions that the matching Pi extension executes in the user's workspace. Local CLI discovery deliberately ignores them so they cannot intercept normal CLI requests. Their placeholder stdio entries fail closed; the server does not launch them. The save capability writes only the language pack's suggested new filename after approval. The run capability separately asks for execution approval, invokes Python or Node without a shell, enforces a 120-second limit and 2 KiB per output stream, and returns a structured process report. An optional `expectedOutput` argument is available only through explicit manifest phrases that ask to verify stdout; the runner records a separate acceptance pass/fail and never infers whole-application success from a zero exit code. Generated programs run with the user's OS permissions and are not sandboxed.

Each manifest may include an `intents` array declaring supported phrases, typed slots, argument bindings, and response templates. Lattice loads these declarations into a generic matcher; there are no calculator-, unit-converter-, or page-fetch-specific recognizer classes. A newly added tool can declare its own supported phrases in its manifest without changing C# code. Patterns are deliberately constrained exact token sequences: `number` and `word` capture one token, `text` captures a phrase, and square-bracketed literal phrases are optional. They are not arbitrary code or unrestricted English. The bundled calculator's follow-up and chained arithmetic phrases are also declared there.

An intent may also declare optional `responseCases`. Each case has a `when` object containing one to eight exact top-level scalar property/value conditions and a `response` template. At most 16 cases are accepted. String, number, and boolean observation properties are compared as exact scalar text; nested objects and arrays are not conditions. The uniquely most-specific matching case wins. If equally specific cases match, no case matches, or the observation is malformed, oversized, or contains duplicate queried properties, Lattice uses the intent's default `response`. Response cases only select the user-facing result template: they do not create facts, alter accepted knowledge, or verify the requested application goal.

## Protocol

External tools communicate through protocol version 1, a language-neutral JSON-lines protocol over standard input and output. The manifest's `command` may name any executable available on the host; Python is used by the bundled examples, not required by the protocol. See [the full manifest and protocol specification](../src/Lattice.Core/Tools/README.md).

Tools requiring permissions are denied by default. Before first use, the CLI asks whether to always allow a tool, allow it for the current session, or deny it. Remembered approvals are stored per tool ID in `lattice.config.json`; use `:permissions` to inspect them and `:permissions revoke <tool-id>` to remove one. `LATTICE_TOOL_PERMISSIONS` remains available as a global pre-grant for non-interactive runs. These checks are not an OS sandbox. External tools run with the current user's OS permissions, so only load and invoke tools you trust.


## Repository evaluation tools

- [Lattice assistant benchmark](Lattice.Assistant.Benchmark/README.md): runs the curated source-prompt benchmark through the production CLI and writes JSON and Markdown reports.
- [Lattice translator evaluation](Lattice.Translator.Evaluation/README.md): evaluates the separate LM Studio natural-language-to-LCE translation boundary.
