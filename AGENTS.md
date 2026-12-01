# Repository guidance

## North star: compounding capability

> Lattice should start out doing a few simple things reliably, but its capabilities should compound. Eventually, we should be able to give it a task it wasn't specifically programmed to perform, and have it solve it by combining things it already knows how to do.

This is the product direction, not merely an aspiration. Future work should make Lattice more capable at solving tasks through reusable language, semantic, knowledge, reasoning, context, planning, and tool-use mechanisms. Do not optimize for the number of supported sentence patterns, commands, or individually implemented workflows.

When choosing work, start from a meaningful end-to-end task. Identify the general capability that is missing, implement that capability without encoding the target task as a special case, and prove the task works by composing it with existing capabilities. Keep the language and reasoning tracks co-evolving: language must faithfully express useful meaning, and reasoning improvements must be usable through ordinary interaction.

See [docs/vision.md](docs/vision.md) for the fuller development philosophy and [the first-use benchmark](docs/benchmarks/first-use-day-out.md) for its concrete scenario and evaluation criteria.

The current candidate first-use task is a constrained day-out plan: given a person's budget, transport limitations, preferences, and a small set of available options, help produce and explain a sensible plan. Treat this as a proving ground, not a product-specific feature request. Use it to expose reusable needs such as goal/constraint representation, missing-information questions, option evaluation, trade-offs, and explanations. Do not add a trip-planning command or domain-specific reasoning branch.

## Product direction

Lattice is a tool-independent symbolic conversational intelligence. It is not an IDE command palette, a collection of coding workflows, or an LLM wrapper.

Keep these concerns independently understandable and changeable:

- Language: parses and expresses meaning.
- Semantics: represents meaning in a language-independent form.
- Intelligence: reasons, maintains goals, plans, and decides what to do.
- Context: holds conversation state, current beliefs, observations, and provenance.
- Knowledge: supplies reusable, declarative knowledge.
- Tools: provide optional capabilities through generic contracts.
- REPL: is an interface and composition root, not a home for reasoning.

## Architectural constraints

- Keep `Lattice.Core` cohesive. Treat `Lattice.Repl` as an ordinary frontend; introduce shared application/client boundaries only when they have concrete responsibilities, and keep every frontend on the same public contract.
- Put tool implementations in the Core `Tools/` area. Do not create a project or adapter for every tool, language, or integration.
- Cognition must not branch on individual tool names or concrete tool classes.
- A tool declares its contract and effects; generic infrastructure discovers, authorizes, invokes, and records it.
- Tool output is untrusted evidence/observation until interpreted. Preserve source and provenance.
- Knowledge packs are declarative data, not executable code. Keep durable knowledge separate from session context and observations.
- No neural model, hosted AI service, or network access is a dependency of Core. Any future language translator is optional, replaceable, and outside the reasoning authority.
- Do not claim full Attempto Controlled English (ACE) support unless the implementation actually conforms to ACE. Clearly name any Lattice-defined subset or derivative.
- Unknown is not false. Do not infer negation from missing information.

## Program-generation direction

The Python code-generation migration's defined acceptance gate is complete. The evidence in [docs/code-generation-acceptance.md](docs/code-generation-acceptance.md), especially §§15.17–15.18, records the removal of the legacy token-rule renderer and its request path, the single shared production emitter, declarative language packs, and the passing generation/execution checks. Do not repeat the historical 28-branch cleanup or describe that migration as unfinished.

This is a bounded symbolic capability, not unrestricted English-to-code generation or a general game engine. Preserve the documented limits, reject unsupported requirements rather than guessing, and do not reintroduce target-language runtime branches, task-keyed routing, or complete prompt-specific program templates. Choose future programming work from a concrete measured failure or a missing reusable capability, and verify the current `main` baseline before each increment.

The active work queue is [`.agents/todo.md`](.agents/todo.md). Its completed game short-prompt milestone and current OpenAI function-tool interoperability work are subsequent capability work, not unfinished items from the historical Python migration. Update the queue only after focused verification and a merged change.

## Development workflow

- Develop language and intelligence as coupled, co-evolving tracks; do not complete one before returning to the other.
- Every supported English construction must map faithfully to semantics that Core can represent and reason over. Every meaningful reasoning capability should have a clear, usable expression in the supported native language.
- Prefer alternating small language and reasoning increments where each has a useful next step, but do not treat alternation as a rigid schedule or add capabilities merely to satisfy it. Concrete correctness defects take priority.
- Validate both sides of the boundary with exact semantic tests, rejection tests, and end-to-end reasoning tests or benchmark cases where applicable.
- Prefer small, independently reviewable PRs that leave the repository runnable.
- Make one vertical improvement at a time. Avoid speculative frameworks and empty abstraction layers.
- Add behavioral tests with each meaningful language, semantic, reasoning, context, or tool feature.
- Run the relevant tests and a Release build before opening a PR. Report what was and was not run.
- Update `.agents/todo.md` when work is completed or priorities change.
- Do not port code from the legacy `Vraxo/Lattice` repository without reviewing its fit against this direction.

## Incremental delivery and progress reporting

The default unit of work is a **small, coherent, independently verifiable pull request**. Build Lattice through a sequence of clear steps, not a large batch of loosely related changes.

- **One logical step at a time.** Each PR should solve one focused problem or add one cohesive capability. Split work when parts can be reviewed, tested, and understood independently.
- **Build directly on the current baseline.** Before starting a step, identify the relevant behavior and constraints already present. Extend them without silently changing unrelated behavior; make dependencies on earlier work explicit.
- **Keep every increment understandable.** Prefer a few focused files and a narrow diff. Avoid combining multiple features, broad refactors, speculative groundwork, and cleanup into one PR. Do not create a giant PR merely to avoid several small ones.
- **Verify each step.** Add or update focused tests, run the relevant test suite and Release build, and inspect the resulting diff. Never describe a change as verified unless the corresponding checks actually ran and passed. If a check cannot be run, state that plainly and do not imply success.
- **Commit in reviewable units.** Each commit should represent a coherent piece of progress. After **every commit**, report the commit and immediately provide a progress indicator showing where the current step stands on the way to a reviewable, mergeable PR. Do not go silent between commits or leave the user guessing whether work is still progressing.
- **Keep the path to a PR visible.** Report the remaining work when useful: implementation, tests, build/CI, review, and PR readiness. Open the PR once the focused increment is ready; do not keep expanding its scope while waiting for the next idea.
- **Stop at the merge boundary.** Once a PR is ready and its checks are known, present the result and its verification status. Treat the merged baseline as the starting point for the next step. Do not begin stacking unrelated future work into the same PR.
- **Choose the next step only after the current one is reviewable.** Use the resulting merged state, tests, and any review feedback to decide what comes next. This makes each increment a clear checkpoint and keeps regressions and reasoning errors local.

## Pull-request auto-merge — mandatory

**EVERY pull request opened for this repository MUST have GitHub auto-merge explicitly enabled. This is a standing requirement for all future work, not an optional convenience and not something that depends on the user remembering to request it.**

- Immediately after creating each PR, explicitly enable auto-merge through GitHub. Do not assume repository-level availability, CI workflows, or branch settings automatically enroll a PR.
- Confirm that the auto-merge request succeeded. If GitHub rejects it, investigate and report the exact blocker; do not silently leave the PR waiting for a manual merge.
- Keep the repository's required status checks and review requirements intact. Auto-merge must wait for the configured requirements; it must never be used to bypass checks or reviews.
- Do not manually merge a PR as a workaround unless the user explicitly asks for that PR to be merged manually.
- Apply this rule to documentation-only PRs, maintenance PRs, refactors, and feature PRs alike.
- Before reporting a PR as ready, state whether auto-merge was successfully enabled. A PR with auto-merge unavailable or not enabled is not considered complete under this workflow.

This instruction is intentionally explicit so it remains discoverable and enforceable by future agents even when prior conversation context is unavailable.

## C# conventions

- Target .NET 11.
- Use nullable reference types and implicit usings.
- Use one class or primary type per file.
- Prefer explicit, small types and deterministic behavior.
- Avoid unnecessary dependencies, reflection-driven magic, and premature abstraction.
- Use Result-style outcomes for expected failures; do not use exceptions for ordinary control flow.

## CI wait-and-check procedure

When a change triggers GitHub Actions or another asynchronous CI workflow, agents must allow the checks time to settle before polling. Do this while the task is still actively running; do not return control to the user merely to wait for CI and ask them to prompt a later status check.

- After pushing the final commit for a PR update, wait **90 seconds** before the first CI status check.
- If the relevant workflow is still queued or in progress, wait another **30–60 seconds** before checking again. Repeat as needed while actively working.
- Once a run completes, inspect its conclusion and failed job/step logs. A failed run requires diagnosis and a corrective change; after pushing that fix, restart the wait-and-check cycle.
- Verify the latest commit's required checks, not an earlier commit's run. Do not treat a stale green run as validation for newer code.
- Do not report a PR as merged until GitHub confirms it is merged. Auto-merge must remain enabled and must wait for all configured checks and review requirements.
- If the execution environment cannot sustain the wait or polling, state the limitation explicitly rather than implying that CI was checked.

This procedure applies to every agent and every PR, including documentation-only changes.
