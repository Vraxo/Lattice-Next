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

## Run approved shell commands through Pi

The extension also registers `lattice_pi_shell` for build, test, and diagnostic commands. It delegates to Pi's native `bash` tool, or to the optional native `powershell` tool when that shell is explicitly requested. It never silently switches shells.

Every invocation requires a fresh Pi confirmation dialog that displays the complete command, the current workspace directory, and the timeout. The command is not started if Pi has no interactive UI or the user declines. The default timeout is 120 seconds; the maximum is 300 seconds. Returned output is capped at 20 KiB, and the result includes the exit code, duration, and truncation status when Pi provides those fields. A non-zero exit is returned as a failed tool result so Lattice can inspect the output instead of treating it as success. The shell manifest also projects the shell, completion status, exit-code text, duration text, truncation flag, and full-output availability as explicitly typed, short-lived observations with the originating tool/call provenance. Raw command output remains in the report rather than being promoted to a semantic fact.

Example requests:

```text
Run command dotnet build
Run command dotnet test
Run bash command git status --short
Run PowerShell command Get-ChildItem
Run shell command with timeout 240 seconds dotnet test
```

Commands run with the user's current OS account, can read or modify any accessible files, and can access the network. They are not sandboxed. The confirmation is an explicit per-command approval, not a security sandbox. Pi must have the requested native shell tool enabled; on Windows, Pi's `powershell` tool is optional, while its default Bash shell uses Git Bash.

## Use Pi's workspace tools from Lattice

The same extension also registers `lattice_pi_workspace`. This client-only tool delegates explicit workspace requests to Pi's own built-in tools:

- Read files with `read file README.md`.
- List directories with `list files in src`.
- Search file contents with `search for TODO in src`.
- Find files by glob with `find files matching **/*.cs in src`.
- Create or replace a file with `write file notes.txt with content Hello from Lattice`.
- Apply one exact replacement with `edit file README.md replacing old text with new text`.

The extension calls `ctx.executeTool()` for the matching native Pi tool and checks that it is callable in the current session. Pi remains responsible for native parameter validation and execution. Nested arguments are capped at 7 KiB and returned text at 24 KiB; image payloads are not forwarded. The declarative write/edit phrases currently accept single-line text; multi-line generated Python/JavaScript source uses the existing structured-artifact save tool. Writes and edits use the ordinary Pi tools and their existing behavior. Workspace outcomes are returned with an explicit `completed` or `failed` status; Lattice selects a distinct response for failures so the error is surfaced as something to inspect rather than a generic successful-looking tool result.

This is a constrained set of manifest-declared phrases, not yet a general autonomous coding loop. It does not expose Bash or PowerShell, execute arbitrary commands, install dependencies, or verify whole-application behavior. For shell work, use Pi directly until a separate execution-permission and confirmation bridge is implemented.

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

## Evidence-guided test inspection

After a test command returns output, Lattice passes the immediately preceding `stdout`, `status`, `exitCode`, and `truncated` observations to `lattice_pi_test_diagnostics`. The tool proceeds only when the process failed with a non-zero exit code and its output was not truncated. The Pi extension parses one failing .NET test record and its stack trace, then returns a source path only when the path resolves to an existing file inside the current workspace. Multiple failures, missing locations, oversized output, and paths outside the workspace (including symlink escapes) do not produce a readable path. The next manifest step can pass that exact `sourceFile` to Pi's native `read` tool. Log contents are treated as data, never as commands or instructions.

### Apply an explicit repair proposal

After the diagnosed source has been read, a user or capable connected Pi code model can supply one exact JSON proposal with `oldText`, `newText`, `testTarget`, and `reason`, encoded as a single canonical base64url token so it fits LCE's bounded intent grammar. The Pi extension decodes the token and validates the exact four-field object before acting. The `lattice_pi_apply_repair_proposal` tool rereads the source and refuses to edit unless the exact old text occurs once. It delegates the replacement to Pi's native `edit` tool, rereads the file to verify the exact change, and accepts only an existing workspace-local `.csproj` or `.slnx` test target. The workspace must opt into the Microsoft.Testing.Platform runner through its `global.json` (as this repository does), and the tool uses the native .NET test selectors `--project` or `--solution`. It then uses the same one-time shell confirmation flow as `lattice_pi_shell` to run `dotnet test --project "<target.csproj>" --configuration Release --verbosity quiet` (or `--solution "<target.slnx>"` for a solution), which asks for a separate one-time approval showing the command and working directory.

The tool does not invent the patch from the failing test output. If the proposal is stale, ambiguous, or cannot be read back, no test rerun occurs. A repair is reported as verified only when the separate test command completes with exit code zero, complete output, and passed-test evidence. This verifies only the named test target; it does not prove unrelated application behavior. The shell still runs with the user's account permissions and is not sandboxed.

## Integration test

CI installs the pinned Pi CLI package and runs `integrations/pi/rpc-integration.test.mjs` in RPC mode against a real `Lattice.Server`. It covers six real-client workflows:

- `Write Pong in Python.` verifies the assistant tool call, explicit save confirmation, file creation, matching tool result, and final Lattice response.
- `Run a Hello World program in Python and verify stdout equals "Hello, world!"` verifies separate save/run confirmations, Python syntax and module preflight, bounded execution, the explicitly requested stdout check, the structured process report, and Lattice's final response.
- `Run a Hello World program in JavaScript.` verifies the same save/run loop using the JavaScript artifact, Node syntax/module checks, Node execution, and the returned process report.
- `Run a Hello World program in Python and verify stdout equals "Goodbye!".` verifies that a normal process exit can still fail an explicit output criterion, and that the failed tool result returns through Pi to Lattice.
- A simulated failing .NET test report passes through an approved shell call, the read-only diagnostics tool, and Pi's native workspace read; the test verifies the exact source file is selected from the current workspace and read without an edit.
- A real temporary .NET test project first fails, then follows the diagnostics and source-read chain, applies one exact supplied patch through Pi's native edit tool, rereads the source, and reruns the named project after a second shell confirmation; CI requires the repaired test to pass.

Before approving either run case, the RPC test client reads the saved file and approves execution only when it matches the expected one-line Hello World program for that language. The test client supplies the confirmations; this is not a human TUI interaction. The production runner still uses the user's permissions and is not sandboxed. The Python cases prove both sides of the explicit stdout check: a match passes, while a mismatch produces a failed tool result even though the interpreter exits normally. The overall application goal remains unverified in either case. These tests prove the specific Hello World cases, not that arbitrary generated applications behave correctly.

## Current limits

- Supported phrases are currently bounded to `write/create/generate/build/make {subject} in python|javascript` or `run {subject} in python|javascript`.
- The embedded sequence-generation route supplies both Python and JavaScript artifacts. Other languages are not advertised by these tools.
- The underlying Lattice runtime must have enough structured knowledge to generate the requested program.
- Files generated by the save tool are saved in the workspace root only. The bounded repair proposal tool can edit one existing file only through Pi's native edit operation; custom project discovery, dependency installation, and autonomous patch generation are not implemented by this integration.
- Python syntax checks use the AST; JavaScript uses `node --check`. Module inspection is best-effort static analysis and does not prove that every dependency is available at runtime. The process-outcome classifier evaluates process evidence only; none of these checks can see application windows, interact with a GUI, verify requested behavior, install dependencies, or repair generated code. The new .NET diagnostics bridge locates one source file for one failing test and reads it; it does not propose or apply a fix or rerun tests.
- CI verifies live Pi RPC generation/save and Python/JavaScript generate/save/run/observe round trips. Interactive TUI behavior and general application-behavior verification remain unverified. Do not treat these tests as evidence that generated programs are sandboxed or that arbitrary applications are correct.
