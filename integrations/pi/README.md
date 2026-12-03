# Pi generated-program workspace integration

This extension connects Lattice's structured Python program generation to Pi's client-side workspace. It is intentionally narrow: it saves a program only when Lattice can produce a structured Python artifact for the requested subject.

## What it does

When the Lattice OpenAI-compatible provider resolves a supported request such as:

```text
Write Pong in Python.
```

it can return a `lattice_save_generated_program` function call. Pi runs this extension's client-side tool. The extension:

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
```

On Linux or macOS, copy both files into `~/.pi/agent/extensions/`:
 
```sh
cp integrations/pi/lattice-workspace.js integrations/pi/process-runner.mjs ~/.pi/agent/extensions/
```

Keep `lattice-workspace.js` and `process-runner.mjs` in the same directory; the extension imports the process runner from the adjacent file.

Pi provides the runtime packages used by the extension; no separate npm installation is required.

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
```

uses a separate client-side tool. It first generates the source through Lattice, asks before saving the new file, and then asks again before executing it. The second confirmation explains that the program runs with your current account permissions and is not sandboxed. Review the saved source before approving execution.

Programs currently run with `python` only. The JavaScript language pack describes syntax but does not yet have a general request-to-program generation route. The process runs in the workspace root with no shell. It is stopped after 120 seconds or when either captured output stream exceeds 2 KiB. Before asking to execute, the extension parses the saved Python source with the standard-library AST parser in a separate Python process. This reads and parses the source but does not import or execute it. A syntax error stops the flow before the run-approval prompt. It then statically extracts top-level import declarations and checks whether their root names resolve with `importlib.util.find_spec` in the selected Python environment. This is best-effort only: conditional imports may be optional, dynamic imports cannot be discovered, and a resolvable module may still fail when used. The checker never imports the generated program and never installs dependencies. Unresolved names are shown before execution approval and returned for the user to review.

The result reports syntax and import-inspection status, discovered and unresolved import names, process status, exit code when available, stdout, stderr, truncation flags, and duration. It also classifies the process outcome, marks the requested application goal as unverified, and emits a bounded next-action code such as `repair-syntax`, `inspect-process-error`, or `verify-application-behavior`. Passing AST parsing proves only that Python accepts the source grammar; it does not prove that imports exist, the program starts successfully, or the requested application works. These fields return to Lattice as sourced, freshness-bounded observations. If execution is declined, the saved file remains and no process is started.

The integration does not install dependencies or create an isolated runtime. For example, a generated Pygame program requires Pygame to be installed in the selected Python environment. Running generated code can read or modify any files available to your user account and can access the network; the confirmation is an explicit execution gate, not a sandbox.

## Integration test

CI installs the pinned Pi CLI package and runs `integrations/pi/rpc-integration.test.mjs` in RPC mode against a real `Lattice.Server`. It covers two real-client workflows:

- `Write Pong in Python.` verifies the assistant tool call, explicit save confirmation, file creation, matching tool result, and final Lattice response.
- `Run a Hello World program in Python.` verifies separate save/run confirmations, syntax and import preflight, bounded Python execution, captured output and exit status, the structured process report, and Lattice's final response.

Before approving the run case, the RPC test client reads the saved file and approves execution only when it matches the expected one-line `print("Hello, world!")` program. The test client supplies the confirmations; this is not a human TUI interaction. The production runner still uses the user's permissions and is not sandboxed. The test proves the tested Hello World acceptance case, not that arbitrary generated applications behave correctly.

## Current limits

- Supported phrases are currently bounded to `write/create/generate/build/make {subject} in python` or `run {subject} in python`.
- Only the embedded Python generation path is advertised by these tools; JavaScript and other languages are not intercepted.
- The underlying Lattice runtime must have enough structured knowledge to generate the requested program.
- Files are saved in the workspace root only. Custom paths, editing existing files, dependency installation, automated test discovery, and repair loops are not implemented by this integration.
- The AST check verifies Python syntax only; import inspection is best-effort static analysis and does not prove that every dependency is available at runtime. The process-outcome classifier evaluates process evidence only; none of these checks can see application windows, interact with a GUI, verify requested behavior, install dependencies, or repair generated code.
- CI verifies a live Pi RPC generation/save round trip against Lattice.Server. The complete generate/save/run/observe sequence and interactive TUI behavior remain unverified. Do not treat the RPC smoke test as evidence that generated programs are sandboxed or behaviorally correct.
