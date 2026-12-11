# Lattice assistant benchmark runner

Run the curated assistant prompt set through Lattice's production CLI without manually entering prompts.

## Requirements

- .NET 11 SDK.
- No LM Studio server or external model is required for the symbolic runtime.

## Run locally

From the repository root:

```powershell
dotnet run --project evaluation/runners/Lattice.Assistant.Benchmark
```

By default, this runs all source prompts once, each in a fresh session. It writes:

- `artifacts/assistant-benchmark-results.json` — complete per-run CLI output, errors, status, utterance kinds, latency, output signatures, and aggregate metrics.
- `artifacts/assistant-benchmark-results.md` — readable summary, category and evaluation-layer breakdowns, per-prompt stability, and individual output summaries.

## Run automatically in GitHub Actions

The main CI workflow runs the benchmark after the full build, .NET test suite, and external Python tool tests pass. It runs for pull requests targeting `main`, pushes to `main`, and manual workflow dispatches.

Each completed benchmark job:

- Adds the Markdown report to the GitHub Actions run summary.
- Uploads both JSON and Markdown reports as the `assistant-benchmark-<run-id>-<attempt>` artifact.
- Retains the artifact for 30 days.
- Attempts to upload reports even when the benchmark process fails, so partial output remains available for diagnosis.

Open the repository's **Actions** tab, select the relevant CI run, and download the benchmark artifact from its **Artifacts** section. The report is also visible directly in the run summary.

The benchmark job is separate from the build/test job and depends on it succeeding. An unhandled prompt is recorded in the report but does not currently fail CI: this seed has no human-reviewed expected outcomes, so execution status must not be confused with semantic correctness.

## Options

```powershell
dotnet run --project evaluation/runners/Lattice.Assistant.Benchmark -- --help
dotnet run --project evaluation/runners/Lattice.Assistant.Benchmark -- --repeat 5
dotnet run --project evaluation/runners/Lattice.Assistant.Benchmark -- --category classification
dotnet run --project evaluation/runners/Lattice.Assistant.Benchmark -- --layer real-world-instruction
dotnet run --project evaluation/runners/Lattice.Assistant.Benchmark -- --id dolly-001 --id dolly-002
dotnet run --project evaluation/runners/Lattice.Assistant.Benchmark -- --repeat 5 --fail-on-unhandled
```

The repeat count must be between 1 and 100. The default is one. Every repetition creates a new CLI session, so knowledge and conversation state never leak between cases.

## What the results mean

The runner reports whether the CLI handled a turn, the resulting utterance kinds, the output, latency, and whether repeated turn outputs were identical. A handled turn is **not** proof of factual accuracy or instruction satisfaction. The prompt set does not yet contain human-reviewed expected meanings or reference answers, so the runner intentionally does not manufacture an accuracy score.

Use one repetition for ordinary development checks. Increase repetitions when investigating nondeterminism or session leakage; repeating deterministic cases many times does not improve the quality of the benchmark. The separate synthetic diagnostics file is not automatically mixed into this source-prompt run.
