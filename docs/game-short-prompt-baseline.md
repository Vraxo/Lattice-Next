# Game short-prompt baseline

## Frozen acceptance prompts

These prompts are fixed for the game-domain milestone; future changes must add
coverage rather than replace the detailed behavioral reference in
[`pong-acceptance.md`](pong-acceptance.md).

1. `Write Pong in Python.`
2. `Create a Pong game.`
3. `Make a two-player paddle-and-ball game where the first player to 11 wins.`

`ShortGamePromptBaselineTests` submits each prompt through
`LatticeRuntimeClient` → the ordinary session `SubmitAsync` entry point and
asserts that none produces a completed program at baseline. The detailed
request's existing interpretation and execution checks remain in
`CanonicalPongInterpretationTests` and `CanonicalPongGenerationTests`.

## Current architecture and missing capability

The ordinary session first calls `KnowledgeDrivenGenerationResponder`. That
path loads the shared sequence knowledge and language packs, extracts semantic
input facts with `SequenceInputFactExtractor`, selects a language pack, and
passes the facts through `SemanticProgramPlanner` and the shared sequence
pipeline. If that path does not produce a program, the session continues into
the existing language parser and response flow. The detailed Pong request is
the proven behavior reference; the three frozen short prompts are not yet
expected to produce code.

Separately, `SemanticWorldModelResourceLoader` combines the embedded semantic
world-model modules. The model already supports concepts, lexical forms,
typed relation signatures, definitions, relation/data assertions, numeric
properties, and a `SemanticWorldModelReasoner`. The audit found reusable
`entity`/type hierarchy support, geometry concepts for geometric objects,
extents and directions, and general typed assertions/numeric values. The
existing mechanics and interaction knowledge does not supply game players,
controls, fields, movement/collision rules, or game scoring/termination
concepts. Those game-level abstractions belong in a small reusable ontology,
not in duplicated geometry/mechanics types. At the recorded initial baseline
there was no game profile, and the request-to-program path did not look up a
named or described game in the semantic world model or project its relationships
and defaults into ordinary program requirements.

## Domain knowledge added during this work

`knowledge/domains/games.toon` now introduces reusable game/player/field/entity,
control/input, state/objective/score, movement/collision/scoring, winning, and
termination concepts, typed relationships, and numeric configuration
properties. `knowledge/domains/pong.toon` describes Pong as profile individuals,
relationships, and numeric defaults (640 × 480 field, paddle/ball dimensions,
positions and speeds, zero initial scores, and eleven-point target). It contains
no source code or ordered implementation recipe. `SemanticGameProfileResolver` now resolves named and descriptive lexemes via
the general reasoner, while `SemanticGameRequirementProjector` converts profile-level player/entity
relationships into ordinary list assignments and typed numeric configuration
into ordinary scalar assignments, with property-level request overrides. Its
requirements are tested through the existing Python planner. These focused
reusable components are not yet wired into the ordinary session generation
route. Projection of game rules into the full movement/collision/scoring/
rendering requirement tree and end-to-end generation remain unfinished; the
profile is semantic data, not evidence that short prompts generate a playable
program yet.

The missing capabilities to investigate are therefore limited to: (1) lexical
and semantic lookup of game profiles from short named or descriptive requests;
(2) retrieval of typed game relationships and configuration defaults; and (3)
reusable projection of those facts into the existing language-neutral program
requirements before the current planner/pipeline. No separate game-generation
route is needed.

## Baseline verification

CI run [46364818489](https://github.com/Vraxo/Lattice-Next/actions/runs/46364818489)
passed the Release build and full .NET/Python suite. The three frozen prompts
were each submitted through the normal session entry point and none returned a
`TaskCompleted` program at baseline. The test deliberately records no more than
that observable result; it does not label a parser fallback as an explicit
rejection. The detailed Pong interpretation and headless execution tests remain
intact and passed in the same run. The anti-shortcut tests passed with game
vocabulary/semantic facts allowed in domain knowledge and representative routes,
source, and recipe patterns rejected.
