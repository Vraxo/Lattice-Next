# Game short-prompt baseline and acceptance evidence

## Frozen prompts

These prompts are fixed for the game-domain milestone; future changes add
coverage rather than replacing the detailed Pong behavior reference in
[`pong-acceptance.md`](pong-acceptance.md).

1. `Write Pong in Python.`
2. `Create a Pong game.`
3. `Make a two-player paddle-and-ball game where the first player to 11 wins.`

## Historical baseline

At the start of this roadmap, `ShortGamePromptBaselineTests` submitted each
prompt through `LatticeRuntimeClient` → ordinary session `SubmitAsync` and
recorded `Rejected` with no utterances. This was the reproducible gap that
motivated Sections 2–5; it is historical evidence, not the current expected
result. The original baseline was verified in CI run
[46364818489](https://github.com/Vraxo/Lattice-Next/actions/runs/46364818489).

## Current path and semantic boundary

The ordinary session (`LatticeRuntimeSession.Process`) tries the shared
knowledge-driven generation responder, then the profile-driven
`SemanticGameGenerationResponder`. The latter has generic game-creation intent
and resolves named or descriptive profiles through the semantic world model and
reasoner. It does not branch on Pong/Breakout names. Numeric and declared input
binding overrides are applied to the resolved profile before the reusable
`SemanticGameProgramComposer` projects facts into ordinary language-neutral
requirements. Profile values supply omitted defaults; request values override
them. Unsupported profiles, conflicting bindings, missing required field data,
or an unsupported selected API capability are rejected rather than filled in
with guessed game behavior.

The composer builds generic declarations and functions for controls, movement,
interaction detection, collision/state updates, scoring, winning/termination,
rendering, and the frame loop. Requirement dependencies are assembled in
order, then validated and realized through the existing `SemanticProgramPlanner`,
selected language pack, `SequenceGenerationPipeline`, and shared sequence
generator. The current embedded interactive-game adapter is Pygame; API
contracts and syntax are pack knowledge, while `games.toon`, `pong.toon`, and
`breakout.toon` contain language-neutral domain concepts and facts. No source
fragment, ordered source recipe, or Pong-specific production path is stored in
the domain profiles. The profile bridge is bounded and symbolic, not unrestricted
English understanding or a general game engine.

## Verified acceptance evidence

CI run [46419057159](https://github.com/Vraxo/Lattice-Next/actions/runs/46419057159)
passed the Release build and full .NET suite, including Python API/tool and
headless generated-program checks. This is post-merge verification for PR #648.

- Each of the three frozen prompts is submitted through the ordinary session
  entry point and returns a completed Python game program.
- Each returned program is extracted and executed unchanged in a deterministic
  headless Pygame harness. Tests verify default 640×480 display dimensions,
  frame pacing, control-driven paddle movement, ball movement and rendered
  pixels, close-event termination, and Pygame cleanup.
- Runtime tests also execute explicit numeric/entity and control-input
  overrides. Core tests verify default/override precedence, rejected
  contradictory values and bindings, renamed entity identifiers, requirement
  composition/planning, and game-profile resolution.
- A second `Breakout` profile resolves from its descriptive lexeme and passes
  the same profile projection/composition/planning path. Full Breakout runtime
  execution is expressly outside this milestone.
- Existing detailed Pong acceptance tests remain in place and exercise wall and
  paddle collisions, scoring, reset, winning, rendering, and cleanup. The
  detailed request is a separate, more explicit behavior reference; the short
  prompts are the proof that profile defaults suffice for the supported simple
  game.
- Anti-shortcut regressions permit reusable game vocabulary and semantic facts
  while rejecting representative task-specific source, route, and recipe
  encodings in production and domain knowledge.

These tests establish deterministic generated behavior for the covered prompts,
not manual desktop playability, arbitrary game requests, a second language, or
complete Breakout generation. The roadmap changes merged in [PR #648](https://github.com/Vraxo/Lattice-Next/pull/648)
and passed the post-merge Release/.NET/Python suite in [CI run 46419057159](https://github.com/Vraxo/Lattice-Next/actions/runs/46419057159).
