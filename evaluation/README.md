# Evaluation

This directory contains benchmark datasets and controlled evaluation scenarios. It is separate from the maintained foundational knowledge corpus in `../knowledge/`.

- `benchmarks/` contains sourced prompt sets and coding-task definitions used by benchmark runners. Diagnostic variations and held-out tasks remain separately identified in their dataset metadata and documentation.
- `scenarios/` contains synthetic, versioned candidate packs used to exercise the generic objective and evidence mechanisms across different task domains. These are test inputs, not default world knowledge or live-world data.

Checked-in scenario packs use TOON v4.4 as their canonical format. The runtime loader also accepts JSON for external compatibility.

## Runners

`runners/` contains the executable .NET evaluation harnesses. These are developer- and CI-invoked programs, not model-callable external capabilities; those live under `../tools/`.

- `runners/Lattice.Assistant.Benchmark/` runs the curated assistant prompt set.
- `runners/Lattice.Coding.Benchmark/` runs the Python coding-task subset.
- `runners/Lattice.Translator.Evaluation/` evaluates the LM Studio translation boundary.
