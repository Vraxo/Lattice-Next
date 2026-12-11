# Pi generated-program workspace integration

This is an optional **Pi host adapter** for Lattice's host-neutral OpenAI tool capabilities. Lattice Core, the server, and the model-facing manifests do not depend on Pi. A normal tool-calling client can implement the same generic functions using its own process runner, workspace APIs, and approval UI; it does not need this extension. This adapter exists only to translate those generic calls into Pi's native tools.

The adapter also implements the optional generated-program save and run functions. It is intentionally narrow: it saves a program only when Lattice can produce a structured artifact for the requested subject.

## Configure the optional model provider

Pi can connect to the Lattice Chat Completions endpoint through its custom OpenAI-compatible provider. Add this entry to `~/.pi/agent/models.json` (on Windows, `%USERPROFILE%\.pi\agent\models.json`), merging it into any existing `providers` object:

```json
{
  "$schema": "https://pi.dev/schemas/models.schema.json",
  "providers": {
    "lattice": {
      "name": "Lattice",
      "baseUrl": "http://127.0.0.1:5000/v1",
      "api": "openai-completions",
      "apiKey": "lattice-local",
      "authHeader": true,
      "compat": {
        "supportsDeveloperRole": false,
        "supportsReasoningEffort": false,
        "supportsStore": false,
        "supportsUsageInStreaming": false
      },
      "models": [
        {
          "id": "lattice-next",
          "name": "Lattice Next",
          "reasoning": true,
          "input": ["text"],
          "cost": {
            "input": 0,
            "output": 0,
            "cacheRead": 0,
            "cacheWrite": 0
          },
          "contextWindow": 8192,
          "maxTokens": 1024
        }
      ]
    }
  }
}
```

The token counts are conservative Pi catalog metadata; Lattice does not enforce token-based limits. The placeholder key is sufficient for loopback-only use when the server has no configured key. If `LATTICE_SERVER_API_KEY` is set, use `"$LATTICE_SERVER_API_KEY"` as `apiKey`, set that variable in Pi's environment, and use HTTPS for non-loopback connections. Restart Pi or open its `/model` picker, then select **Lattice Next**.

## What it does

When the Lattice OpenAI-compatible provider resolves a supported request such as:

```text
Write Pong in Python.
```

it can return a `save_generated_program` function call. Pi runs this extension's client-side tool. The extension:

1. Creates a short-lived Lattice session and submits the corresponding generation request.
2. Requires exactly one structured `generatedArtifact` from the runtime.
3. Validates the suggested filename, language, and source size.
4. Asks the user before writing.
5. Saves the source in the current Pi workspace root using Pi's file-mutation queue and exclusive file creation.
6. Returns the actual client result to Lattice, which formats that result as the final assistant response.

Lattice does not write to the workspace or execute the client tool. Existing files are never overwritten. The extension uses only Lattice's suggested leaf filename; it does not accept a path from the model. Saving is refused when Pi has no interactive UI.

## Install on Windows

From the repository root, copy the extension into Pi's global extension directory:

```powershell
$extensionDirectory = Join-Path $env:USERPROFILE ".pi\agent\extensions"
New-Item -ItemType Directory -Force $extensionDirectory | Out-Null
Copy-Item ".\integrations\pi\lattice-workspace.js" (Join-Path $extensionDirectory "lattice-workspace.js") -Force
Copy-Item ".\integrations\pi\process-runner.mjs" (Join-Path $extensionDirectory "process-runner.mjs") -Force
$sharedDirectory = Join-Path $env:USERPROFILE ".pi\agent\shared"
New-Item -ItemType Directory -Force $sharedDirectory | Out-Null
Copy-Item ".\integrations\shared\test-diagnostics.mjs" (Join-Path $sharedDirectory "test-diagnostics.mjs") -Force
Copy-Item ".\integrations\shared\test-results.mjs" (Join-Path $sharedDirectory "test-results.mjs") -Force
```

On Linux or macOS, copy both files into `~/.pi/agent/extensions/`:
 
```sh
cp integrations/pi/lattice-workspace.js integrations/pi/process-runner.mjs ~/.pi/agent/extensions/
mkdir -p ~/.pi/agent/shared
cp integrations/shared/test-diagnostics.mjs integrations/shared/test-results.mjs ~/.pi/agent/shared/
```

Keep `lattice-workspace.js` and `process-runner.mjs` in the same directory; the extension imports the process runner from the adjacent file.

Pi provides the runtime packages used by the extension; no separate npm installation is required.

## Adapt the generic process capability

The Lattice server advertises the host-neutral `run_command` function from `tools/client-process`. Its schema contains only a command and optional timeout; it has no Pi, Bash, or PowerShell field. The model asks for a process operation, and each connected client decides how to execute it.

This adapter maps `run_command` to a native Pi process tool available in the current session (Bash when available, otherwise PowerShell). Before every invocation, Pi displays the exact command, workspace directory, and timeout and asks for a one-time confirmation. A declined or unavailable process call is not retried through another runner. The default timeout is 120 seconds; the maximum is 300 seconds. Returned output is capped at 20 KiB and includes status, exit code, duration, and truncation metadata.

Example request:

```text
Run command dotnet test
```

Commands run with the user's current OS account, can read or modify accessible files, and can access the network. They are not sandboxed. The approval dialog is an execution gate, not a security sandbox.

## Adapt the generic workspace capability

The server advertises focused workspace functions from individual manifests: `read_file`, `create_file`, `edit_file`, `delete_file`, `move_file`, `list_directory`, `find_files`, `search_files`, and `create_directory`. Read, edit, list, find, and search map to Pi's native file tools. Create, delete, move, and directory creation are implemented by this adapter and require one-time confirmation. Creation and moves refuse to overwrite existing files. Lattice.Server never accesses local workspace paths.

Examples:

```text
Read file README.md
List files in src
Search for TODO in src
Find files matching **/*.cs in src
Write file notes.txt with content Hello from Lattice
Edit file README.md replacing old text with new text
```

Nested arguments are capped at 7 KiB and returned text at 24 KiB; image payloads are not forwarded. Workspace operations return an explicit `completed` or `failed` status. A successful read may also return the generic workspace-relative `path` field, which later manifest intents can bind through `$previous.path`. The workspace adapter verifies diagnostic paths against the canonical current workspace before returning them.

## Adapt generic test diagnostics

The server advertises `test_diagnostics` from `tools/client-test-diagnostics`. It consumes typed output, status, exit code, and truncation fields from the immediately preceding process result. The shared parser lives in `integrations/shared/test-diagnostics.mjs`; it knows about .NET test output, but it does not depend on Pi or any host API. It returns a generic relative `path` only when one failing test and one unambiguous in-workspace source location can be established. Multiple failures, incomplete output, and outside-workspace locations stop the workflow.

This adapter supplies the current workspace directory and verifies the returned path against its real location. A connected client without Pi can provide the same diagnostics function using the shared parser and its own workspace root.\n\n## Adapt generic test result assessment\n\nThe server advertises `test_results` from `tools/client-test-results`. It consumes typed output, status, exit code, and truncation fields from the immediately preceding process result. The shared parser in `integrations/shared/test-results.mjs` recognizes bounded .NET VSTest and Microsoft Testing Platform summaries and checks that the counts are internally consistent. It reports passed, failed, partial (skipped tests), or inconclusive evidence. The Pi adapter maps the generic function to this shared parser; it does not add test-result semantics to Lattice Core or the server.\n\nA passed result verifies only the reported test suite. It deliberately keeps `goalAssessment` as `unverified`; broader application verification still requires acceptance criteria and supporting evidence for the requested behavior.

After inspection, a model can propose a specific source edit and call `edit_file`; it can then read the file back and call `run_command` to rerun tests. There is deliberately no composite repair function and no Pi-specific repair intent in Lattice. The model chooses the next generic function based on the actual tool results, while the connected host remains responsible for its own file and process approvals.


## Run

Start Lattice from the repository root so its default `tools` directory includes the client-only save manifest:

```powershell
dotnet run --project src/Lattice.Server -- --urls http://127.0.0.1:5000
```

In another terminal, launch Pi in the project directory using the Lattice model configured in `%USERPROFILE%\.pi\agent\models.json`:

```powershell
pi --model lattice/lattice-next
```

The extension defaults to `http://127.0.0.1:5000`. Set `LATTICE_SERVER_URL` in the process that launches Pi to use another server URL. When Lattice uses `LATTICE_SERVER_API_KEY`, set the same variable in Pi's environment. Use HTTPS for non-loopback connections.

Now submit a supported source-generation request, for example:

```text
Write Pong in Python.
```

Pi should ask for confirmation before creating `pong.py` in the workspace root. If that file already exists, the save is refused and the original file is left untouched.

## Run a generated program

A request such as:

```text
Run Pong in Python.
Run a Hello World program in JavaScript.
```

uses a separate client-side tool. It first generates the source through Lattice, asks before saving the new file, and then asks again before executing it. The second confirmation explains that the program runs with your current account permissions and is not sandboxed. Review the saved source before approving execution.

The extension runs Python with `python` and JavaScript with `node`, in the workspace root and without a shell. A process is stopped after 120 seconds or when either captured output stream exceeds 2 KiB. Before asking to execute, the extension parses Python with the standard-library AST parser or checks JavaScript with `node --check`; neither syntax check imports or executes the generated source. It then performs best-effort static module inspection without importing the program: Python imports are extracted from the AST and checked with `importlib.util.find_spec`, while JavaScript literal `import`, re-export, and `require()` references are scanned and checked with Node's module resolver. Conditional and dynamic references may be missed, the JavaScript scan may produce false positives, and a resolvable module may still fail when used. The checker never executes generated source and never installs dependencies. Unresolved names are shown before execution approval and returned for the user to review.

The result reports syntax and module-inspection status, discovered and unresolved dependencies, process status, exit code, stdout/stderr, truncation flags, and duration. It also classifies the process outcome and keeps the overall application goal unverified after process completion. When the request explicitly includes `and verify stdout equals "…"`, the runner compares captured stdout with that expected text after ignoring one trailing line ending. The report adds `acceptanceAssessment: "passed"` or `"failed"` (or `"not-evaluated"` when the process failed or output was truncated). Quote expected text containing punctuation so the text matcher preserves it. This verifies only the stated stdout criterion; it does not prove broader application behavior. Passing AST parsing proves only that Python accepts the source grammar; it does not prove that imports exist, the program starts successfully, or the requested application works. These fields return to Lattice as sourced, freshness-bounded observations. If execution is declined, the saved file remains and no process is started.

The integration does not install dependencies or create an isolated runtime. For example, a generated Pygame program requires Pygame to be installed in the selected Python environment. Running generated code can read or modify any files available to your user account and can access the network; the confirmation is an explicit execution gate, not a sandbox.


## Integration test

CI installs the pinned Pi CLI package and runs `integrations/pi/rpc-integration.test.mjs` in RPC mode against a real `Lattice.Server`. It covers seven real-client workflows:

- `Write Pong in Python.` verifies the assistant tool call, explicit save confirmation, file creation, matching tool result, and final Lattice response.
- `Run a Hello World program in Python and verify stdout equals "Hello, world!"` verifies separate save/run confirmations, Python syntax and module preflight, bounded execution, the explicitly requested stdout check, the structured process report, and Lattice's final response.
- `Run a Hello World program in JavaScript.` verifies the same save/run loop using the JavaScript artifact, Node syntax/module checks, Node execution, and the returned process report.
- `Run a Hello World program in Python and verify stdout equals "Goodbye!".` verifies that a normal process exit can still fail an explicit output criterion, and that the failed tool result returns through Pi to Lattice.
- The generic process capability maps to Pi's native process runner; the RPC test verifies successful and non-zero exits, fresh confirmation for each command, and that no Pi shell name appears in the Lattice function arguments.
- The generic workspace capability delegates read, write, edit, grep, find, and list requests to Pi's native file tools and returns results through the ordinary OpenAI tool-result round trip.
- A real temporary .NET test project first fails, then the model composes generic diagnostics and workspace calls to locate, read, and edit the source, reads it back, and calls the generic process function to rerun the project. Pi only maps those calls to its local APIs.

Before approving either run case, the RPC test client reads the saved file and approves execution only when it matches the expected one-line Hello World program for that language. The test client supplies the confirmations; this is not a human TUI interaction. The production runner still uses the user's permissions and is not sandboxed. The Python cases prove both sides of the explicit stdout check: a match passes, while a mismatch produces a failed tool result even though the interpreter exits normally. The overall application goal remains unverified in either case. These tests prove the specific Hello World cases, not that arbitrary generated applications behave correctly.

## Current limits

- Supported phrases are currently bounded to `write/create/generate/build/make {subject} in python|javascript` or `run {subject} in python|javascript`.
- The embedded sequence-generation route supplies both Python and JavaScript artifacts. Other languages are not advertised by these tools.
- The underlying Lattice runtime must have enough structured knowledge to generate the requested program.
- Files generated by the save capability are saved in the workspace root only. The generic workspace function can edit existing files through Pi's native edit permission path, but it does not invent patches. Test repair is a model-composed sequence of generic diagnostics, workspace, and process calls; there is no composite repair function in Lattice.
- Python syntax checks use the AST; JavaScript uses `node --check`. Module inspection is best-effort static analysis and does not prove that every dependency is available at runtime. The process-outcome classifier evaluates process evidence only; none of these checks can see application windows, interact with a GUI, verify requested behavior, or install dependencies. The .NET diagnostics capability only identifies one unambiguous in-workspace path from complete test output; the model must inspect the file and decide whether a change is warranted.
- CI verifies live Pi RPC generation/save and Python/JavaScript generate/save/run/observe round trips. Interactive TUI behavior and general application-behavior verification remain unverified. Do not treat these tests as evidence that generated programs are sandboxed or that arbitrary applications are correct.
