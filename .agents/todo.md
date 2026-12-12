# Lattice — sequential roadmap

## Product goal

Lattice should turn a user's request into a generated program that can be inspected, run through a compatible client, and assessed against explicit behavioral acceptance criteria. It should report what is actually supported by evidence, what failed, and what remains unknown.

The existing game-domain milestone demonstrates this end to end for short Pong requests. The next project milestone generalizes evidence-backed verification beyond game generation and beyond caller-authored criteria.

## Architecture boundaries

- Core, Runtime, Server, generic manifests, and shared verification logic remain host-neutral. Host-specific code stays under `integrations/<host>/` and its dedicated workflow.
- Domain knowledge describes entities, relationships, rules, and values. It must not contain task-specific source code, stored solutions, ordered implementation recipes, or generation shortcuts.
- Criteria may be derived only from explicit typed request/domain meaning or supplied structured criteria. Never derive them by inspecting generated source or guessing from prose in logs.
- Tool output remains an untrusted observation. Evidence must retain exact tool/call provenance, timestamps, freshness, and an explicit, defensible association with a criterion.
- A successful build, process exit, or test suite may satisfy only the criteria it actually covers. It never proves unrelated application behavior.
- Keep the implementation narrow, composable, testable, and language/host neutral. Reuse existing semantic requirements, manifests, and observation contracts instead of creating parallel engines.
- Work through the milestones in order. Each item must have focused positive and negative tests; mark it complete only after merge and successful post-merge CI.
- Update each milestone's Result only with capabilities and checks that are actually merged and verified.

---

## 1. Establish the short-prompt baseline

- [x] Freeze three acceptance prompts: "Write Pong in Python.", "Create a Pong game.", and "Make a two-player paddle-and-ball game where the first player to 11 wins." (baseline record: [docs/game-short-prompt-baseline.md](../docs/game-short-prompt-baseline.md))
- [x] Keep the existing detailed Pong request as the behavioral reference; do not replace its proven movement, collision, scoring, rendering, and cleanup tests.
- [x] Submit the three short prompts through the ordinary session entry point and record what Lattice currently recognizes, generates, or rejects.
- [x] Trace the existing world-model lexicon/reasoner and the interactive request-to-program path; record only the missing domain lookup and projection capabilities.
- [x] Refine the anti-shortcut guard: allow legitimate game vocabulary and semantic facts in domain knowledge while continuing to reject task-specific production routes, stored source, and program-shaped recipes. Add tests for both allowed facts and forbidden shortcuts.

**Section exit:** We have reproducible short-prompt failures, a known reuse path, and a guard that distinguishes domain knowledge from hard-coded solutions.

**Result:** The three frozen prompts reproducibly return `Rejected` with no utterances through the ordinary session path; the existing detailed behavioral reference is retained. The path trace and allowed-fact/forbidden-shortcut tests pass in CI run [46365060767](https://github.com/Vraxo/Lattice-Next/actions/runs/46365060767); exact baseline assertions are now encoded in the test suite.

## 2. Add a reusable game ontology

- [x] Audit existing geometry, motion, interaction, mechanics, and scoring concepts; list what can be reused without modification.
- [x] Add only the missing general game types, such as game, player, playing field, game entity, control, game state, objective, score, and winning condition.
- [x] Add lexical forms and ordinary synonyms for the new general concepts so different natural phrasings resolve to the same concepts.
- [x] Add typed relation signatures for a game's players/entities, an entity's field and controls, movement, collision, scoring, objectives, and termination conditions.
- [x] Add only the numeric properties needed to express reusable game configuration, such as dimensions, movement speed, and a winning score; reuse existing numeric property support.
- [x] Add focused loader and reasoner tests for memberships, relation typing, lexical resolution, and numeric assertions.

**Section exit:** The world model can represent and resolve basic game concepts and their relationships without knowing anything about Pong or Python.

**Result:** `games.toon` adds the reusable ontology, reuses the existing entity hierarchy and geometric-object type, and validates typed relations/numeric properties through the world-model loader and reasoner. Focused tests pass in CI run [46365060767](https://github.com/Vraxo/Lattice-Next/actions/runs/46365060767).

## 3. Describe Pong as facts, not as a program

- [x] Add Pong as a game individual with lexical forms for "Pong" and the paddle-and-ball game description.
- [x] Describe its two players, playing field, paddles, and ball using the general game relations.
- [x] Describe paddle controls and the ball/paddle/wall interactions using reusable control, movement, and collision concepts.
- [x] Describe the scoring rule and winning condition as domain relationships, not ordered programming steps.
- [x] Add sensible default values for field size, controls, movement, and winning score as typed data assertions.
- [x] Test that the reasoner retrieves the complete Pong profile and its defaults, and that the domain file contains no source text or generation-step sequence.

**Section exit:** Lattice can answer what Pong is, what participates in it, how its rules work, and which defaults apply—without containing instructions for implementing it.

**Result:** `pong.toon` now stores the game, players, entities, controls, interactions, scoring/winning conditions, and numeric defaults as semantic facts. Loader/reasoner profile tests and the anti-shortcut scan pass in CI run [46365060767](https://github.com/Vraxo/Lattice-Next/actions/runs/46365060767).

## 4. Turn game knowledge into ordinary program requirements

- [x] Resolve a named game from a short request through the existing semantic world model and lexical resolver; do not add a Pong keyword branch.
- [x] Resolve an unnamed description such as "a two-player paddle-and-ball game" to the same game profile when its declared facts support that identification.
- [x] Apply game defaults only for details the request leaves unspecified; verify that explicit dimensions, controls, and winning scores take precedence.
- [x] Project game entities and their state into existing generic declarations, bindings, and expressions; derive identifiers from the model/request rather than fixed Pong variable names.
- [x] Project movement and collision relationships into ordinary reusable arithmetic, conditional, and assignment requirements.
- [x] Project scoring and winning relationships into ordinary reusable state updates, conditions, and loop termination requirements.
- [x] Compose the resulting requirements in dependency order and pass them through the existing validator, planner, language pack, and sequence pipeline.
- [x] Add focused tests showing that the same domain-to-requirement logic works with different entity names and configuration values, with no game-name checks in production code.

**Section exit:** A short game request plus domain facts produces a complete language-neutral requirement tree through reusable reasoning and projection. Pong is data, not a special case in the runtime.

**Result:** Merged in [PR #648](https://github.com/Vraxo/Lattice-Next/pull/648). The generic profile resolver, override precedence, renamed-entity projection, dependency-ordered requirement composition, and Breakout profile reuse are covered by the focused suite; Release build and full .NET/Python CI passed on the merged result in [run 46419057159](https://github.com/Vraxo/Lattice-Next/actions/runs/46419057159).

## 5. Prove that short prompts are enough

- [x] Generate a complete Pong program for "Write Pong in Python." through the ordinary session entry point, with no extra implementation details in the prompt.
- [x] Generate equivalent playable programs for the other two frozen prompts; verify the game rules remain equivalent even when wording differs.
- [x] Execute the generated source unchanged in the existing deterministic headless harness; verify controls, movement, collisions, scoring, winning, rendering, and close cleanup.
- [x] Verify explicit user overrides change the generated behavior, while omitted details use the domain defaults.
- [x] Add a small second game profile, such as Breakout, using the same general game ontology; verify its entities and rules resolve without adding a game-specific parser, mapper, or planner branch. Full Breakout code generation is outside this milestone.
- [x] Add regression checks that domain knowledge contains only semantic facts and configuration, while production code and knowledge contain no Pong-specific solution path or stored program.
- [x] Run the Release build, full .NET suite, short-prompt interpretation tests, generated-program execution tests, and existing Pong regression tests.
- [x] Update the architecture and acceptance documentation with the actual domain-knowledge path, verified prompts, results, and remaining limitations.
- [x] **FINAL GOAL — Verify and record completion:** "Write Pong in Python." alone generates a complete playable Pong game through the normal shared pipeline; equivalent short descriptions work; domain knowledge describes the game rather than its implementation; and the second game profile demonstrates reuse without a special-case code path.

**Section exit:** The short-prompt goal is demonstrated end to end, all behavioral and anti-shortcut checks pass, and there are no hidden prerequisites deferred to another roadmap.

**Result:** Merged in [PR #648](https://github.com/Vraxo/Lattice-Next/pull/648). The three frozen prompts generate through normal session submission and execute unchanged in the headless harness; the detailed Pong suite covers collision, scoring/reset, winning, rendering, and cleanup. Override/rejection, Breakout reuse, and anti-shortcut tests pass. The architecture and acceptance docs record the verified path and limitations. The merged main commit passed the full Release/.NET/Python suite in [CI run 46419057159](https://github.com/Vraxo/Lattice-Next/actions/runs/46419057159). Full Breakout runtime generation is outside scope.

---

## 6. OpenAI function tool-call interoperability

### Goal

Allow OpenAI Chat Completions clients to receive genuine function tool-call responses from Lattice's existing declarative tool capabilities. Reuse manifest-declared intents and the shared tool contracts; do not invent an LLM-based tool selector or execute client-owned tools on the server.

- [x] Discover the same external tool manifests from the server that the REPL uses.
- [x] Resolve a user message through the generic manifest intent resolver and return a standard OpenAI `assistant.tool_calls` response when the matching function is advertised by the client.
- [x] Emit the corresponding tool-call fields and `finish_reason: "tool_calls"` in streamed responses.
- [x] Test matching, unadvertised-function rejection, and streamed tool-call framing.
- [x] Document the constrained matching behavior and current multi-turn limitations.
- [x] Preserve assistant tool-call history and ingest matching `role: "tool"` results on follow-up requests without repeating the same tool call.
- [x] Preserve tool observations as ordered, immutable conversation context with their producing tool ID, raw content, and OpenAI tool-call/function provenance; keep observations separate from accepted facts and rules.
- [x] Parse bounded invariant-culture numeric scalar results into typed `ToolObservationEvidence`, preserving `ExternalObservation` provenance; reject JSON objects, prose, exponent notation, and oversized values.
- [x] Add explicit typed projections for additional supported tool-result formats without promoting raw output to trusted facts.
- [x] Add opt-in manifest bindings from exact JSON result properties to explicit semantic subjects, attributes, and primitive value types; project only matching values into separately sourced, freshness-bounded semantic observation evidence.
- [x] Let active objective evaluation consume fresh, explicitly mapped text observations for known candidates and matching text-valued objective attributes, retaining external-source provenance.
- [x] Consume explicitly currency-bound numeric observations in matching monetary objective conditions; reject missing or mismatched currency metadata.
- [x] Add typed boolean objective values and exact equality semantics; consume explicitly bound boolean observations for matching objective attributes.
- [x] Add unit-bearing numeric objective values and exact-unit `AtMost` comparisons; consume explicitly unit-bound numeric observations and reject unit mismatches.
- [x] Retain fresh, explicitly mapped observations independently of an active objective and expose a read-only session query by exact subject and attribute; keep the evidence outside the trusted knowledge base.
- [x] Add a constrained question-answering consumer for mapped observations, with exact subject/attribute matching, conflict detection, freshness filtering, and external-source provenance.
- [x] Honor `tool_choice: "none"`, `"auto"`, and `"required"`, plus forced function choices when the recognized manifest intent matches; reject unsatisfied forced/required choices instead of silently violating the request.
- [x] Support parallel tool calls and multiple recognized calls where the runtime can justify them.
- [x] Consume client tool results, format completed manifest requests, and advance declared same-tool chains without executing client tools on the server.
- [x] Verify a complete tool-call round trip with a real OpenAI-compatible client, then document the exact supported client behavior.

**Round-trip verification update:** TestServer coverage verifies manifest matching, tool-call history, simulated client results, and declared continuation chains. CI also runs a real compatible-client adapter process in RPC mode against a real `Lattice.Server`. Run [47098667780](https://github.com/Vraxo/Lattice-Next/actions/runs/47098667780) passed the live adapter test: it loaded the optional workspace adapter, submitted `Write Pong in Python.`, handled the save-confirmation request through the host's RPC UI protocol, and verified the assistant tool-call message, matching tool result, Lattice's final manifest-formatted response, and saved `pong.py`. The test does not execute the generated program or cover the interactive TUI.

**Current result:** The server returns standards-shaped function tool calls and accepts matching OpenAI `assistant.tool_calls` / `role: "tool"` history. Ordered conversation context retains tool ID, call ID, function name, and raw content. Typed projections now cover bounded numeric scalars and bounded flat JSON objects containing primitive string, decimal, boolean, or null properties; both retain `ExternalObservation` provenance and reject unsupported or oversized input. The structured projection is deliberately not a semantic interpretation: property names are not predicates. Tools may now opt in to explicit manifest bindings that name the exact result property, semantic subject, attribute, primitive value type, and freshness window; the runtime projects matching values into separately sourced semantic observation evidence but does not insert them into accepted knowledge or supply them to symbolic reasoning. Numeric calculator follow-ups remain supported through deterministic manifest intent matching. Active objective evaluation can now consume fresh, explicitly mapped text observations after chronological OpenAI conversation replay, but only for known candidates and objective attributes expecting text. Explicitly currency-bound numeric observations can satisfy matching monetary objective conditions. Boolean observations can satisfy explicit boolean objective conditions using exact equality; other numeric values can satisfy `AtMost` conditions only with exact manifest-declared unit matches; no implicit unit conversion is performed. Fresh mapped observations are now retained for the session even when no objective is active and can be retrieved through an exact subject/attribute read-only session API. Retrieval returns only unexpired evidence and preserves tool/call/function/source provenance; it does not add facts or rules or feed the reasoning engine. A constrained observation-answer API now answers only exact subject/attribute queries when all current mapped values agree; conflicting values return an ambiguous result with their source metadata. It remains separate from trusted knowledge and symbolic reasoning. Natural-language question parsing over observations, broader reasoning, and adaptive goal-directed planning remain outstanding. The OpenAI endpoint now consumes matching client tool results, verifies their call IDs, function names and arguments against the manifest intent, returns the declared response template on completion, and advances bounded `then` chains across different manifest tools when each continuation consumes the previous numeric observation. This remains deterministic manifest-defined continuation, not a general planner. The endpoint also emits multiple tool calls when each semicolon- or newline-separated clause independently resolves to exactly one advertised manifest intent; it rejects the entire set rather than partially emitting calls when any clause is unresolved or ambiguous. Streamed responses preserve stable zero-based call indices and unique call IDs. Conjunctions are deliberately not split, and client-side execution remains the client's responsibility.


## 7. Expose deterministic execution traces as collapsible thinking

### Goal

Expose structured, observable runtime outcomes separately from user-facing answers through the OpenAI-compatible API. Compatible clients can render the trace as a collapsible thinking block without presenting it as private chain-of-thought.

- [x] Build trace entries from structured turn results rather than parsing formatted answer strings.
- [x] Emit trace entries only for the latest user turn; replay earlier messages for state without repeating their traces.
- [x] Return the trace in `reasoning_content` while keeping the final answer in `content`.
- [x] Emit the trace before final content in SSE responses and include a concise trace for manifest tool-call resolution.
- [x] Verify non-streaming and streaming response shapes in the server TestServer suite.
- [x] Verify the collapsible thinking block in a live compatible client.

**Section exit:** Clients that understand OpenAI-compatible reasoning content can display a deterministic execution trace separately from the answer; clients that ignore the field still receive the ordinary answer.

**Result:** The server emits deterministic trace text from structured runtime outcomes in `reasoning_content`, limited to the latest user turn in each response. Earlier messages are still replayed to reconstruct state, but their trace entries are not repeated. For a message containing both a fact assertion and a question, the user-facing `content` contains only the answer while the fact-storage acknowledgement and evidence summary remain in `reasoning_content`; standalone fact statements retain their acknowledgement. A live compatible-client run confirmed the collapsible thinking UI. Text/thinking interoperability is verified; a live client-side tool-call round trip remains outstanding.

---

## 8. Make generated programs usable by an agent host

### Goal

Turn knowledge-driven program generation into an observable workspace workflow. Lattice should expose generated source as structured data, let a compatible host save and run it using client-side tools, and then use the returned results to decide whether the request is complete or blocked. Lattice must not write to the user's workspace or execute client tools on its own.

- [x] Expose generated source, language, and a safe suggested filename as a structured artifact alongside the display message.
- [x] Add client-only manifest discovery for HTTP hosts without exposing those tools to the local CLI.
- [x] Convert a supported explicit generation request into a client-side save-tool call using the structured artifact; save only the suggested leaf filename and never overwrite an existing file.
- [x] Consume the matching write result and report only the actual client-reported outcome.
- [x] Verify the complete generation-and-save flow in a live adapter process.
- [x] Add bounded Python and JavaScript run actions with separate explicit save/run approvals, a workspace working directory, no shell, a 120-second limit, and capped output.
- [x] Wire JavaScript structured generation and execution through the optional host adapter.
- [x] Expose host-native read, write, edit, grep, find, and list operations through a client-only Lattice workspace tool.
- [x] Delegate through the host's nested tool execution context, preserving native validation and hooks while bounding arguments and returned output.
- [x] Verify real read, edit, grep, find, list, and write effects in a live adapter RPC workspace.
- [x] Expose the host's native process runner through a separate client-only process function.
- [x] Require a fresh per-command approval showing exact command, workspace directory, and timeout; fail closed when no interactive UI or requested shell is available.
- [x] Bound shell command size, runtime, and returned output; preserve exit status so failed commands are visible to Lattice.
- [x] Verify approved successful and failing process commands in a live adapter RPC process.
- [x] Retain structured process status, exit code, stdout, stderr, and duration as freshness-bounded sourced observations.
- [x] Classify process outcomes and select a bounded next action; keep the application goal unverified when only process evidence is available.
- [x] Select manifest-declared tool outcome responses from bounded exact scalar result fields, preferring a unique most-specific match and falling back to the default on ambiguity or invalid observations.
- [x] Compare explicitly requested stdout against captured output after a successful process exit; report acceptance separately and keep the overall application goal unverified.
- [x] Parse saved Python with the standard-library AST and JavaScript with `node --check` before offering execution; reject syntax errors without running the source.
- [x] Statically inspect Python imports and JavaScript literal module references before execution approval; report unresolved names without importing generated code or installing packages.
- [x] Verify the complete generate → save → run → observe workflow in a live adapter process.
**Current result:** Generated programs carry structured Python or JavaScript artifacts with exact source and safe language-pack-derived filenames. Client-only manifests and the optional host adapter support approved, non-overwriting saves and separate save/run confirmations. Python runs with `python`; JavaScript runs with `node`. Both run without a shell in the workspace root, with a 120-second timeout and 2 KiB stdout/stderr caps. Before execution approval, Python is parsed with the isolated standard-library AST parser and JavaScript with `node --check`; neither syntax check executes the program. Python imports are read from the AST and checked with `importlib.util.find_spec`; JavaScript literal `import`, re-export, and `require()` references are scanned and checked with Node's module resolver. These module checks are best-effort: conditional/dynamic imports may be missed, the JavaScript scan may produce false positives, and successful resolution does not prove runtime compatibility. No checker imports the generated program or installs dependencies. Process reports return through the client tool result with function/call provenance and freshness-bounded observations for syntax, modules, process status, exit code, stdout/stderr, duration, acceptance assessment, and process assessment. The run manifest uses bounded response cases to choose a final message for normal exit, failure, timeout, preflight failure, explicit stdout pass, or explicit stdout mismatch; ambiguous or unusable observations fall back to the default response. These response templates do not add facts or verify broader application behavior. The classifier distinguishes declined execution, cancellation, syntax failure, launch failure, timeout, output-limit termination, non-zero exit, and normal process exit. It never marks an application goal verified from process completion alone: a zero exit yields `process-succeeded`, `goalAssessment: unverified`, and `nextAction: verify-application-behavior`. CI run [47103600400](https://github.com/Vraxo/Lattice-Next/actions/runs/47103600400) passed three live adapter RPC cases: Python generation/save, Python Hello World execution, and JavaScript Hello World execution. CI run [47106649891](https://github.com/Vraxo/Lattice-Next/actions/runs/47106649891) passed four live adapter RPC cases, adding a deliberate stdout mismatch: the process exited with code 0, the explicit acceptance check failed, and the failed tool result returned through the adapter to Lattice. The run tests inspect saved source before approving execution and verify the returned process reports. They demonstrate those explicit Hello World cases, not arbitrary application behavior. Explicit stdout acceptance is now checked independently when the user asks for it: stdout must match exactly apart from one trailing line ending, and the report records pass/fail without promoting `goalAssessment` beyond `unverified`. A mismatch is returned as a failed tool result even when the process itself exits with code 0; failed or truncated processes cannot pass the criterion. The adapter exposes a bounded client-only workspace bridge for the host's native read, write, edit, grep, find, and list tools. It delegates through the host's nested tool execution API, preserving native argument validation and hooks; Lattice never accesses local files directly. The bridge limits serialized nested arguments to 7 KiB and returned text to 24 KiB. Real RPC coverage verifies workspace effects in a temporary directory. The optional adapter maps generic process calls to the host's native runner; the advertised function carries only a command and timeout, while runner selection and approval remain client-side. Every invocation requires a new interactive confirmation showing the exact command, workspace directory, and timeout; non-interactive use and unavailable runners fail closed. Commands run with the current OS account and are not sandboxed. The bridge defaults to 120 seconds, caps execution at 300 seconds, caps command text at 4 KiB and returned output at 20 KiB, and returns exit status so non-zero commands become failed tool results. The completed full CI run [47316421535](https://github.com/Vraxo/Lattice-Next/actions/runs/47316421535) passed the Release build, full .NET/Python suites, and all adapter RPC scenarios including process execution and native workspace operations. GUI interaction, broad application-behavior checks, arbitrary test discovery, dependency management automation, and autonomous repair remain outstanding. CI run [47309856973](https://github.com/Vraxo/Lattice-Next/actions/runs/47309856973) passed the full build/test workflow and all five adapter RPC scenarios, including the six native workspace operations.



## 9. Continue bounded workflows across tool manifests

### Goal

Allow one manifest-declared tool result to drive a follow-up call to a different discovered tool, without hardcoding tool combinations or interpreting arbitrary tool output as instructions.

- [x] Preserve ordinary single-intent resolution and existing same-tool chains.
- [x] Split bounded `then` sequences only when the complete input does not already resolve as one intent.
- [x] Resolve each continuation across all discovered manifest recognizers and reject ambiguous or unsupported steps before the first invocation.
- [x] Require every continuation to depend on the previous numeric observation; reject steps that also resolve without that observation.
- [x] Bind each next tool's arguments only after the previous tool result arrives, and stop if the actual result is not usable.
- [x] Add cross-tool coverage using unit conversion followed by calculation, plus rejection coverage for unrelated follow-up steps.
- [x] Document the bounded cross-tool behavior and its numeric-only limitation.

**Result:** Merged in [PR #701](https://github.com/Vraxo/Lattice-Next/pull/701). A unit-converter result can now feed a calculator continuation through the generic resolver; no tool-specific route is added. Chains remain limited to eight steps, require unique manifest matches, and pass only numeric observations through `$previous`. Release build, full .NET/Python tests, and live adapter RPC CI passed in [run 47494220322](https://github.com/Vraxo/Lattice-Next/actions/runs/47494220322).

---

## 10. Host-neutral client capability composition

### Goal

Keep Lattice independent of the client, agent, or execution harness. The server advertises ordinary OpenAI function schemas; the connected client implements them using its own process, workspace, and approval APIs. A host-specific adapter is optional and is not a dependency of Core, the server, or the manifests.

- [x] Define generic client-only manifests: `run_command`, focused workspace functions, and `test_diagnostics`.
- [x] Keep process arguments host-neutral: command and timeout only; the client chooses its own process runner.
- [x] Use focused workspace function contracts and a typed `$previous.path` result for cross-tool read/edit continuations.
- [x] Remove tool-ID and host-specific status checks from Core's typed path-reference resolver.
- [x] Move the bounded .NET test-output parser to `integrations/shared`; it returns a workspace-relative `path` and does not depend on a host API.
- [x] Remove the composite repair-proposal executor. The model composes ordinary diagnostics, workspace read/edit, read-back, and process functions using actual tool results.
- [x] Keep host-specific implementation in a separate adapter directory; map only the generic contracts to native host operations.
- [x] Remove obsolete host-specific client manifests so the server advertises only generic capability names.
- [x] Rename generated-program client-only manifest directories to `client-generated-program` and `client-run-generated-program`; their function contracts remain host-neutral.
- [x] Verify the Release build, full test suite, generic Core chain test, and live adapter RPC flow in CI before merging.

**Boundary:** Lattice Core and the server know only generic function schemas, typed arguments, and tool-result observations. They never call a host API or choose a host's filesystem/process implementation. Any compatible client or custom application can implement the same contract. The optional host adapter and its tests prove only that the generic contract can be translated to native operations.

**Result:** Merged in [PR #707](https://github.com/Vraxo/Lattice-Next/pull/707). The generic process, workspace, and test-diagnostics contracts are host-neutral; Core and the server contain no host-specific capability logic. Typed `$previous.path` references carry workspace-relative paths across tools, while the shared diagnostics parser has no host API dependency. The composite repair executor and obsolete host-specific manifests were removed. The optional adapter maps the generic contracts to native operations. Release build, full .NET/Python suites, shared diagnostics tests, Core continuation coverage, and live adapter RPC integration all passed in CI.

---

## 11. Evidence-based verification foundation — complete

### Goal

Represent independently assessable application criteria, connect them only to explicit provenance-bearing observations, and aggregate their status conservatively.

- [x] Add .NET VSTest and Microsoft Testing Platform summary assessment.
- [x] Add Python `unittest` summary assessment with bounded output and count consistency checks.
- [x] Keep test-run assessment distinct from overall application-goal assessment.
- [x] Add typed acceptance criteria, explicit criterion-to-observation mappings, and conservative aggregation.
- [x] Validate exact tool ID, observation attribute, typed value, tool-call provenance, timestamp, and freshness before accepting evidence.
- [x] Preserve caller-supplied criteria and mappings in the session API.
- [x] Derive typed semantic game criteria from declared movement, collision, scoring, and winning-condition facts.
- [x] Attach derived criteria to successful game-generation sessions without inventing evidence mappings.
- [x] Preserve the source concept and semantic relation in each generated criterion assessment.
- [x] Add end-to-end session regression coverage proving generated game criteria remain required but unverified until real mapped observations arrive.
- [x] Verify Release build, full .NET/Python tests, generic-boundary guard, and optional adapter integration.

**Result:** Merged across [PR #710](https://github.com/Vraxo/Lattice-Next/pull/710), [#716](https://github.com/Vraxo/Lattice-Next/pull/716), [#719](https://github.com/Vraxo/Lattice-Next/pull/719), [#721](https://github.com/Vraxo/Lattice-Next/pull/721), [#722](https://github.com/Vraxo/Lattice-Next/pull/722), and [#723](https://github.com/Vraxo/Lattice-Next/pull/723). Sessions now retain criteria derived from typed semantic game facts and expose their source concept/relation. The evaluator still reports them unverified because no evidence mappings are inferred. Explicit caller configuration remains supported and replaces generated criteria. PR and post-merge Release/.NET/Python CI plus optional adapter runs passed, including [post-merge CI #3067](https://github.com/Vraxo/Lattice-Next/actions/runs/48049222321) and [adapter #24](https://github.com/Vraxo/Lattice-Next/actions/runs/48049222239).

**Remaining limitation:** Automatic criteria derivation now covers typed semantic game facts and typed sorting/filtering requirements in ordinary generation. Other program requirement types are intentionally not treated as behavioral criteria until their meaning and appropriate verification method are explicit. Task-appropriate evidence associations are still explicitly configured; neither is inferred from generated code, logs, or process completion.

---

## 12. Derive criteria from generic semantic program requirements — complete

### Goal

Make criteria derivation reusable for ordinary program-generation requests, not dependent on game ontology or a game-specific factory. Derive candidates from the language-neutral semantic requirement tree that was already used to produce the program.

- [x] Define criterion-source metadata that can identify either a semantic-domain fact or a generic program-requirement node.
- [x] Add a host- and language-neutral factory that walks `SemanticProgram` and derives criteria only from requirement types with explicit behavioral meaning.
- [x] Start with typed sorting and filtering semantics; preserve the requirement type and exact tree path as provenance.
- [x] Leave syntax-only constructs, imports, declarations, and unsupported requirements without inferred behavioral criteria.
- [x] Connect candidates from the ordinary scalar generation path to the session lifecycle; clear prior criteria when a new generation request has no derivable candidates.
- [x] Test ascending/descending sorting, filtering, nested requirement paths, deterministic IDs, unsupported constructs, and the fact that derived criteria have no evidence or mappings.

**Exit condition:** A non-game natural-language program request produces criteria from the same semantic requirement tree that generated its program. Criteria remain candidates, not evidence, and their source path is inspectable.

**Result:** Merged in [PR #724](https://github.com/Vraxo/Lattice-Next/pull/724), with final lifecycle and deterministic-ID regression coverage in [PR #725](https://github.com/Vraxo/Lattice-Next/pull/725). The planner exposes its validated `SemanticProgram` without changing the existing entry point used by other callers. The generic factory derives candidates only from `SortRequirement`, `FilterRequirement`, `SemanticSortExpression`, and `SemanticFilterExpression`; it traverses the requirement/expression tree to find those typed nodes but does not infer criteria from imports, declarations, control flow, or output text. IDs are deterministic hashes of the exact source path. Session assessments expose the source requirement path and node type. Ordinary generation replaces prior criteria; when no supported behavioral criterion is derived, the old assessment is cleared. Sorting/filtering, nested provenance, unsupported syntax, repeatable IDs, and game-to-ordinary-request replacement are covered by tests. PR #724 full CI #3069 and adapter #26 passed; post-merge full CI #3070 and adapter #27 passed.

---

## 13. Define explicit verifier coverage contracts — complete

### Goal

Let a verifier state exactly which acceptance criteria it checked and what it observed, without letting arbitrary tools or logs choose their own authority.

- [x] Define a generic, bounded verification-result contract that can identify criterion IDs, outcome, verifier identity, tool-call provenance, and freshness.
- [x] Specify which client capabilities may emit each result type and which criteria they are allowed to cover.
- [x] Keep syntax, dependency, process, test-suite, and application-behavior results as distinct result categories.
- [x] Reject unknown criterion IDs, unsupported result types/outcomes, missing or mismatched provenance, invalid timestamps, conflicting duplicate claims, and oversized payloads.
- [x] Keep all verifier declarations host-neutral; adapters may translate host-native outputs but may not redefine verification semantics.
- [x] Add contract tests and a live generic-client TestServer round trip, including an allowed test-suite claim and rejection of the same claim against a sorting criterion.

**Exit condition:** A client can report structured coverage of an exact criterion, and Lattice can validate the result without reading natural-language claims from logs.

**Result:** Merged in PR #726, with tool-scoped verifier identity hardening in PR #727. Tool manifests can declare verifier capabilities with a manifest-local ID, result category, allowed criterion kinds, exact criterion-ID/outcome JSON property names, and a bounded freshness window. The server validates exact tool identity, tool-call/function provenance, criterion membership and kind, outcome, observation/freshness timestamps, unique JSON properties, and output/capability/result-count limits. Verifier claims are exposed as acceptance_criteria.verificationResults but are intentionally not fed into the evaluator: goal status stays unverified until Section 14 adds deterministic association. Duplicate detection scopes a verifier ID to its emitting tool, because capability IDs are local to each manifest. Core parser tests, manifest-validation tests, allowed/disallowed criterion-kind TestServer coverage, the existing HTTP serialization regression, full CI, and optional adapter integration passed in PR and post-merge workflows.

---

## 14. Associate verifier results with criteria deterministically

### Goal

Remove the need for callers to manually build every low-level tool/attribute/value mapping while avoiding probabilistic evidence selection.

- [x] Define explicit, declarative compatibility between criterion kinds and verifier-result kinds.
- [x] Match only exact criterion identifiers or explicitly declared criterion categories; never use fuzzy text similarity as proof.
- [x] Preserve the full chain from criterion source to verifier declaration to tool observation.
- [x] Define behavior for partial coverage, failed checks, stale evidence, repeated runs, and conflicting results.
- [x] Keep unknown or unsupported criteria unverified rather than treating absence of a check as success.
- [x] Retain the existing manual mapping API as an explicit override and compatibility path.
- [x] Test positive, negative, ambiguous, stale, conflicting, and unrelated-result cases.

**Exit condition:** Lattice can associate declared verification results with the exact criteria they cover, with deterministic provenance and no guessed proof.

**Result:** Merged in [PR #784](https://github.com/Vraxo/Lattice-Next/pull/784). Core declares the result-kind/criterion-kind compatibility matrix; tool manifests may narrow it but cannot widen it. Claims bind by exact, case-sensitive criterion ID. Each tool call contributes at most one claim per criterion, while repeated calls from the same verifier remain separate observations. Fresh agreeing results retain their provenance, conflicting fresh results produce a conflicting criterion, and older stale results remain in claim history without overriding newer fresh evidence. Criterion evidence now includes manifest-local verifier ID and result kind alongside tool/call IDs and freshness. Manual observation mappings remain supported. The parser, mapper, evaluator, manifest, and session tests cover compatible/incompatible pairs, exact identity, ambiguity, partial/failed/inconclusive results, stale/fresh reruns, conflicts, and unrelated observations. Release build, full .NET tests, and external Python checks passed in [CI run 48973310922](https://github.com/Vraxo/Lattice-Next/actions/runs/48973310922).

---

## 15. Coordinate the end-to-end verification loop

### Goal

Use generic client tools to check the remaining criteria after a program is generated, while keeping approvals and execution on the client side.

- [ ] Expose the outstanding criteria and their evidence gaps as structured session state.
- [ ] Select only checks whose declared coverage matches an outstanding criterion.
- [ ] Request client-side approval before saving, running, installing dependencies, or invoking external checks.
- [ ] Collect verifier results chronologically and update criterion/goal status after every observation.
- [ ] Stop when all required criteria are satisfied, a required criterion fails, evidence conflicts, or no supported check remains.
- [ ] Report verified, failed, partially verified, stale, and unverified criteria with concise explanations and source provenance.
- [ ] Exercise the full generate → save → approve → run/check → observe → evaluate workflow through a compatible client, including declined and failed actions.

**Exit condition:** One ordinary generation session can carry a request from generated artifact to an evidence-backed assessment, without Lattice executing client-owned tools or claiming more than the observations establish.

---

## 16. Diagnose failures and perform bounded repair

### Goal

Use failed or unverified criteria to focus inspection and repair rather than repeatedly changing unrelated code.

- [ ] Identify the smallest failed criterion set and its supporting observations.
- [ ] Request focused diagnostics/read operations from the client using declared generic capabilities.
- [ ] Propose narrow edits tied to the failed criterion and observed failure.
- [ ] Preserve the previous result and evidence history; mark evidence invalidated by a source change as stale.
- [ ] Require fresh approval for edits and execution.
- [ ] Re-run only the checks needed to reassess affected criteria, then evaluate the whole required set again.
- [ ] Bound repair attempts and stop on ambiguity, missing capabilities, repeated failure, or user refusal.
- [ ] Verify the loop with controlled failing programs and regressions that prevent unrelated criteria from being marked satisfied.

**Exit condition:** A compatible client can carry out a bounded, evidence-directed repair cycle with explicit approvals and fresh verification after changes.

---

## 17. Expand application-behavior coverage

### Goal

Add verification methods for behavior that static checks, process status, and ordinary test summaries cannot establish.

- [ ] Add test discovery only through explicit client capabilities and bounded discovery results.
- [ ] Add GUI/visual interaction as an optional generic capability with structured observations and explicit approval.
- [ ] Define observable behavior contracts for interaction, rendering, state changes, and cleanup.
- [ ] Keep unavailable, unsupported, or ambiguous checks unverified.
- [ ] Add dependency management as a separate approved capability; never silently install packages.
- [ ] Test capability absence, platform variation, stale screenshots/state, and contradictory observations.

**Exit condition:** Lattice can verify additional externally observable behaviors while preserving the same host-neutral evidence model and conservative goal aggregation.

---

## Explicit non-goals

- Do not turn Lattice into a general game engine or add full Breakout generation merely to expand the game catalog.
- Do not introduce a second planner or task-specific generation routes for verification.
- Do not treat generated source, model explanations, arbitrary log text, or successful process exit as proof of application behavior.
- Do not move host APIs, approvals, filesystem access, or process execution into Lattice Core or the server.
- Do not make GUI automation, autonomous package installation, or autonomous repair prerequisites for basic program generation.
