# Lattice — Understand games as domain knowledge

## Goal

A user should be able to ask Lattice simply:

> Write Pong in Python.

Lattice should recognize Pong as a known kind of game, retrieve its entities, rules, objectives, and sensible defaults from the semantic world model, derive the necessary program requirements, and generate a complete playable game through the existing interactive generation path.

The user should not have to explain the entire implementation in English. A short prompt should be enough because the relevant *game knowledge* already exists.

The knowledge base must describe what the game is and how it works, not how to write its source code. There must be no Pong-specific parser, mapper branch, semantic requirement, generation route, ordered program recipe, or stored source fragment.

## Working rules

- Complete sections in order. Each checkbox is one small, independently verifiable change.
- Reuse the current semantic world model, reasoner, request interpreter, program requirements, planner, Python pack, and shared pipeline.
- Inspect existing geometry, mechanics, interaction, and programming concepts before adding anything. Reuse existing concepts instead of creating duplicates.
- Domain knowledge may describe games, entities, properties, rules, relationships, and default values. It must not contain source code, source fragments, ordered implementation steps, or a program-shaped template.
- Keep game rules independent of programming language and library. Pygame belongs in the language/API knowledge, not in the definition of Pong.
- Convert domain meaning to ordinary reusable program requirements. Do not add a Pong-specific branch or a second game-generation engine.
- Explicit details in the user's prompt override defaults from domain knowledge. Missing details may use declared defaults; ambiguous or unsupported details must not be silently invented.
- Keep changes narrow, test both successful and rejected cases, and mark work complete only after focused tests pass and changes are merged.
- After each section, replace its **Result** line with a brief statement of the working capability and the verification that proves it.
- Do not turn this into a general game engine, a new programming language, or a project to encode every game.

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

- [ ] Resolve a named game from a short request through the existing semantic world model and lexical resolver; do not add a Pong keyword branch.
- [ ] Resolve an unnamed description such as "a two-player paddle-and-ball game" to the same game profile when its declared facts support that identification.
- [ ] Apply game defaults only for details the request leaves unspecified; verify that explicit dimensions, controls, and winning scores take precedence.
- [ ] Project game entities and their state into existing generic declarations, bindings, and expressions; derive identifiers from the model/request rather than fixed Pong variable names.
- [ ] Project movement and collision relationships into ordinary reusable arithmetic, conditional, and assignment requirements.
- [ ] Project scoring and winning relationships into ordinary reusable state updates, conditions, and loop termination requirements.
- [ ] Compose the resulting requirements in dependency order and pass them through the existing validator, planner, language pack, and sequence pipeline.
- [ ] Add focused tests showing that the same domain-to-requirement logic works with different entity names and configuration values, with no game-name checks in production code.

**Section exit:** A short game request plus domain facts produces a complete language-neutral requirement tree through reusable reasoning and projection. Pong is data, not a special case in the runtime.

**Progress (verified on the active branch; completion awaits merge):** The generic resolver handles the three frozen named/descriptive requests and rejects unsupported profiles. Numeric/entity and declared control-input overrides take precedence over defaults; conflicting values/bindings are rejected. The profile composer projects entities/state, controls, movement, collision, scoring, winning/termination, graphics, and the frame loop into ordinary requirements in dependency order. Renamed-entity/non-default configuration tests and a second Breakout profile exercise the same resolution/projection/composition/planning path. The three frozen requests now generate through normal session submission. Focused and full Release/.NET/headless-Python verification passed in CI run [46417966725](https://github.com/Vraxo/Lattice-Next/actions/runs/46417966725). No production game-name branch or source recipe was added. The checkboxes remain open until the branch is merged and the section exit is confirmed against the merged result.

**Result:** Verified on the active branch; pending merge/section-exit confirmation.

## 5. Prove that short prompts are enough

- [ ] Generate a complete Pong program for "Write Pong in Python." through the ordinary session entry point, with no extra implementation details in the prompt.
- [ ] Generate equivalent playable programs for the other two frozen prompts; verify the game rules remain equivalent even when wording differs.
- [ ] Execute the generated source unchanged in the existing deterministic headless harness; verify controls, movement, collisions, scoring, winning, rendering, and close cleanup.
- [ ] Verify explicit user overrides change the generated behavior, while omitted details use the domain defaults.
- [ ] Add a small second game profile, such as Breakout, using the same general game ontology; verify its entities and rules resolve without adding a game-specific parser, mapper, or planner branch. Full Breakout code generation is outside this milestone.
- [ ] Add regression checks that domain knowledge contains only semantic facts and configuration, while production code and knowledge contain no Pong-specific solution path or stored program.
- [ ] Run the Release build, full .NET suite, short-prompt interpretation tests, generated-program execution tests, and existing Pong regression tests.
- [ ] Update the architecture and acceptance documentation with the actual domain-knowledge path, verified prompts, results, and remaining limitations.
- [ ] **FINAL GOAL — Verify and record completion:** "Write Pong in Python." alone generates a complete playable Pong game through the normal shared pipeline; equivalent short descriptions work; domain knowledge describes the game rather than its implementation; and the second game profile demonstrates reuse without a special-case code path.

**Section exit:** The short-prompt goal is demonstrated end to end, all behavioral and anti-shortcut checks pass, and there are no hidden prerequisites deferred to another roadmap.

**Progress (verified on the active branch; completion awaits merge):** All three frozen prompts generate via normal session submission, and their unchanged Python output executes in the deterministic headless harness with controls, frame movement, rendered entities, pacing, close handling, and cleanup assertions. The detailed Pong acceptance tests continue to exercise collision, score/reset, winning, render, and cleanup behavior. Runtime and core tests cover defaults, numeric/entity/control overrides, rejected conflicts, and renamed entities. The Breakout profile passes shared resolution, composition, and planner checks; full Breakout runtime code generation is outside this milestone. The anti-shortcut regression suite and full Release/.NET/Python CI passed in run [46417966725](https://github.com/Vraxo/Lattice-Next/actions/runs/46417966725). The architecture and acceptance reports now describe the actual profile-to-requirements path, tested evidence, and limitations. Checklist items and the final goal remain unchecked until merge and final merged-result confirmation.

**Result:** Verified on the active branch; pending merge/final acceptance confirmation.
