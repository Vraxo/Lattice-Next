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
  client-generated-program/
    tool.json
    main.py
    test_main.py
  client-run-generated-program/
    tool.json
    main.py
    test_main.py
  client-process/
    tool.json
    main.py
  client-workspace/
    tool.json
    main.py
  client-test-diagnostics/
    tool.json
    main.py
  example-tool/
    tool.json
    main.py
```

Lattice reads tool manifests when the host starts. It does not execute tools during discovery. A tool starts only when selected and invoked. The default discovery root is `./tools`, relative to the CLI's working directory. Set `LATTICE_TOOLS_DIR` to use another root. Manifests may declare `"clientOnly": true`: local CLI discovery skips these capabilities, while `Lattice.Server` includes them in its OpenAI function catalogue. The server never executes a client-only function. Any connected OpenAI tool-calling client can implement the advertised function using its own process, filesystem, approval, or other host APIs. Lattice Core and the server know only the generic function schema, arguments, and tool-result observations; they do not depend on Pi or another agent harness. The optional Pi integration is one adapter that maps these functions onto Pi native tools.

## Bundled examples

The calculator and unit converter are ordinary external tools, not C# implementations compiled into Core or the CLI. Their Python source and manifests live in this directory and use only Python's standard library:

- `calculator`: exact decimal addition, subtraction, multiplication, and division.
- `unit-converter`: length (mm, cm, m, km), mass (mg, g, kg), volume (ml, l), and time (s, min, h).
- `web-search`: timestamped result titles, source URLs, domains, and snippets from public search providers through DDGS, with no account, API key, or user-hosted service.
- `web-page-fetch`: bounded extraction of public HTML/plain-text pages with URL, retrieval time, DNS/IP, redirect, content-type, and size checks.

To use these bundled examples, install Python 3 and make its `python` command available on `PATH`. The calculator, unit converter, and page fetcher have no pip dependencies. Install the web-search dependency once from the repository root with `python -m pip install -r tools/web-search/requirements.txt`. Web search uses public search pages and may be rate-limited or temporarily unavailable; it does not require an API key or a separate search server.

The `client-process` manifest advertises the generic `lattice_process` function. It accepts a command and optional timeout; it does not name a shell, execution API, or agent framework. A connected client chooses its local process runner, applies its own approval policy, and returns a structured process result. The sample Pi adapter maps this contract to its native Bash or PowerShell tools, displays the command and working directory for approval, and returns exit status, duration, stdout, and truncation metadata. Commands run with the user's account permissions and are not assumed to be sandboxed.

The `client-workspace` manifest advertises the generic `lattice_workspace` function for read, write, edit, grep, find, and list operations. The connected client implements these operations with its own workspace tools and permission policy. The optional Pi adapter maps them to Pi's native file tools; another host can provide a different implementation without changing Lattice or the manifest. Workspace reads may return a generic relative `path` field that a subsequent manifest intent can bind through `$previous.path`.

The `client-test-diagnostics` manifest advertises a read-only `lattice_test_diagnostics` function. It consumes typed process-result fields from the immediately preceding call and parses bounded .NET test output. It returns a `path` only when exactly one failing test and one workspace-relative stack-trace location can be established. Log contents are treated as untrusted data and are never executed or followed as instructions. The shared parser lives under `integrations/shared`; the Pi adapter supplies its current workspace directory and verifies the canonical path before returning it.\n\nThe `client-test-results` manifest advertises a read-only `lattice_test_results` function. It consumes the immediately preceding generic process result and assesses bounded .NET test summaries when exactly one recognized summary is present, counts are consistent, output is complete, and process metadata agrees. It distinguishes passed, failed, partially passed (with skipped tests), and inconclusive runs. A passing test suite is evidence only for that suite; the result always leaves the overall application goal unverified. The shared parser lives under `integrations/shared`; the optional Pi adapter maps the function to the host-neutral contract.

The `client-generated-program` and `client-run-generated-program` manifests expose optional client-side functions for saving and running generated programs. Their names and argument schemas are host-neutral. A connected client must implement the function and provide its own workspace, execution, and approval behavior. The optional Pi adapter performs these actions through Pi's native workspace and process tools. The server only advertises these functions; it never writes files or executes generated source itself. Generated programs run with the user's OS permissions and are not sandboxed.

Each manifest may include an `intents` array declaring supported phrases, typed slots, argument bindings, and response templates. Lattice loads these declarations into a generic matcher; there are no calculator-, unit-converter-, or page-fetch-specific recognizer classes. A newly added tool can declare its own supported phrases in its manifest without changing C# code. Patterns are deliberately constrained exact token sequences: `number` and `word` capture one token, `text` captures a phrase, and square-bracketed literal phrases are optional. They are not arbitrary code or unrestricted English. The bundled calculator's follow-up and chained arithmetic phrases are also declared there.

An intent may also declare optional `responseCases`. Each case has a `when` object containing one to eight exact top-level scalar property/value conditions and a `response` template. At most 16 cases are accepted. String, number, and boolean observation properties are compared as exact scalar text; nested objects and arrays are not conditions. The uniquely most-specific matching case wins. If equally specific cases match, no case matches, or the observation is malformed, oversized, or contains duplicate queried properties, Lattice uses the intent's default `response`. Response cases only select the user-facing result template: they do not create facts, alter accepted knowledge, or verify the requested application goal.

## Protocol

External tools communicate through protocol version 1, a language-neutral JSON-lines protocol over standard input and output. The manifest's `command` may name any executable available on the host; Python is used by the bundled examples, not required by the protocol. See [the full manifest and protocol specification](../src/Lattice.Core/Tools/README.md).

Tools requiring permissions are denied by default. Before first use, the CLI asks whether to always allow a tool, allow it for the current session, or deny it. Remembered approvals are stored per tool ID in `lattice.config.json`; use `:permissions` to inspect them and `:permissions revoke <tool-id>` to remove one. `LATTICE_TOOL_PERMISSIONS` remains available as a global pre-grant for non-interactive runs. These checks are not an OS sandbox. External tools run with the current user's OS permissions, so only load and invoke tools you trust.


## Repository evaluation tools

- [Lattice assistant benchmark](Lattice.Assistant.Benchmark/README.md): runs the curated source-prompt benchmark through the production CLI and writes JSON and Markdown reports.
- [Lattice translator evaluation](Lattice.Translator.Evaluation/README.md): evaluates the separate LM Studio natural-language-to-LCE translation boundary.
