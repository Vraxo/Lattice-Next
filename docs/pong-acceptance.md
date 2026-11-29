# Interactive program acceptance baseline

## Frozen user request

```text
Write a Python program using Pygame that plays Pong. Initialize Pygame, open a window that is 640 wide and 480 tall, and run the game at 60 frames per second.
Set paddle1_y to 210 and set paddle2_y to 210 and set ball_x to 320 and set ball_y to 240 and set ball_dx to 4 and set ball_dy to 3 and set score1 to 0 and set score2 to 0.
The player controls the left paddle with the W and S keys and the right paddle with the up and down arrow keys.
Keep the game running while score1 is less than 11 and score2 is less than 11. Set ball_x to ball_x + ball_dx and set ball_y to ball_y + ball_dy. While the W key is held, set paddle1_y to paddle1_y - 5. While the S key is held, set paddle1_y to paddle1_y + 5. While the up arrow key is held, set paddle2_y to paddle2_y - 5. While the down arrow key is held, set paddle2_y to paddle2_y + 5.
When ball_y is less than 8 and ball_dy is less than 0 then set ball_dy to -ball_dy. When ball_y is greater than 472 and ball_dy is greater than 0 then set ball_dy to -ball_dy.
When ball_x is less than 38 and ball_x is greater than 20 and ball_y is greater than paddle1_y and ball_y is less than paddle1_y + 60 and ball_dx is less than 0 then set ball_dx to -ball_dx. When ball_x is greater than 602 and ball_x is less than 620 and ball_y is greater than paddle2_y and ball_y is less than paddle2_y + 60 and ball_dx is greater than 0 then set ball_dx to -ball_dx.
When ball_x is less than 0 then set score2 to score2 + 1 and set ball_x to 320 and set ball_y to 240. When ball_x is greater than 640 then set score1 to score1 + 1 and set ball_x to 320 and set ball_y to 240.
When score1 is at least 11 then print 'player one wins'. When score2 is at least 11 then print 'player two wins'.
Clear the screen to black. Draw the left paddle as a white rectangle at x 20 and y paddle1_y with width 10 and height 60. Draw the right paddle as a white rectangle at x 610 and y paddle2_y with width 10 and height 60. Draw the ball as a white circle at x ball_x and y ball_y with radius 8. Draw score1 as a white rectangle at x 10 and y 10 with width score1 * 8 and height 10. Draw score2 as a white rectangle at x 10 and y 30 with width score2 * 8 and height 10. Present the frame.
Close the window at any time to quit the game.
```

The score is rendered as two horizontal bars (eight pixels per point), not text.
Movement is specified per frame at 60 FPS; no elapsed-time multiplication is
implied. Section 3 must still independently prove that clock-return values can
participate in arithmetic. Winning prints the specified message and ends the
loop; closing the window must also terminate and release Pygame resources.

## Verified acceptance evidence

The frozen request above is consumed directly from this document by the tests;
there is no separately maintained reference game. Tests submit it through
`session.SubmitAsync`, extract the returned Python fence and execute that source
unchanged. Initial-state variants change the **request**, not the program after
generation. Test-only event/key/clock adapters control external observations;
they do not overwrite generated program state or repair emitted code.

| Gate | Merged evidence | What passed |
| --- | --- | --- |
| Full interpretation | #622, `CanonicalPongInterpretationTests` | Exact ordered setup, state, loop, conditional, drawing, timing and cleanup requirements; normal API/semantic planning. |
| Canonical execution | #622, `CanonicalPongGenerationTests` | Three frames, window dimensions, ball/paddle/background pixels, event polling, one clock, close-before-next-frame and cleanup. |
| Controls / changed values | #623, same runtime test class | All four keys with simultaneous input; changed names, dimensions, initial positions, speeds, control directions, timing and API receiver arguments. |
| Collision / scoring / winning | #624, same runtime test class | Fourteen initial-state variants: wall/paddle hits, misses and direction guards; both score attributions/resets; score-bar boundaries; both winner messages and natural exits. |
| Reuse | #625, `InteractiveShapeGenerationTests` | Smaller rectangle/W–S and circle/up–down requests, changed dimensions/speed/color/rate, pixels/presentation, early close and cleanup, without production additions. |
| Anti-shortcut | #626, `InteractiveGenerationShortcutGuardTests` and runtime identity-invariance test | Production source and decoded JSON lack game-specific routes/facts/solution state; removing the game name produces identical source. Lexical guard is a regression tripwire, not an obfuscation-proof verifier. |
| Build and suites | CI run `46252505229`, head `52ba877f63aafa8de804d692dec352e554ae9155` (#627) | Release solution build; full .NET suite including request-to-program and generated execution tests; Python tool suites and headless Pygame environment checks. All steps successful. |

### Completion record

All six sections of `.agents/todo.md` are complete against the automated
acceptance criteria. The evidence is merged: #622–#624 for complete-request
interpretation and behavioral execution, #625 for smaller interactive-program
reuse, #626 for anti-shortcut/task-identity invariance, and #627 for the as-built
documentation and another successful full verification run. No generation
code, knowledge or requested behavior is deferred behind a new roadmap.

The normal entry point produces the executable game by composing the stated
requirements through the shared pipeline, not by selecting a named-game
solution. “Complete” here is the bounded, automated request-to-program and
behavioral goal, not an assertion of unrestricted English synthesis or human
play-testing. The limitations below remain explicit scope boundaries rather
than hidden unfinished acceptance tasks.

### What this establishes—and does not

The automated evidence establishes that this ordinary request produces an
executable interactive game with the requested controls, movement, collisions,
scoring, rendering, win termination and close behavior through the shared
pipeline. Reuse is evidenced by two different smaller interactive requests,
not inferred merely from the absence of a game-name branch.

This is a supported, bounded phrasing subset, not arbitrary English program
synthesis. Natural drawing targets `screen`; the renamed-surface variant uses
explicit request-side API arguments. Global policies require one unambiguous
top-level repetition and reject reserved-name conflicts. Cleanup is normal-path,
not exception-safe `finally`. Headless test adapters prove deterministic behavior,
not keyboard focus/driver behavior on every desktop. No human two-player play
session, subjective feel, or cross-platform display qualification is claimed.

### Reproduce automated verification

From a checkout with .NET 11 and Python installed:

```sh
python3 -m venv .venv-test
. .venv-test/bin/activate
python -m pip install -r tests/python/requirements.txt
dotnet build Lattice.slnx --configuration Release
dotnet test Lattice.slnx --configuration Release --no-build
python -m unittest discover -s tests/python -p 'test_*.py'
```

CI additionally runs the external Python tool tests in `.github/workflows/ci.yml`.
There is no local .NET SDK in the agent workspace; the build/suite results above
come from the identified successful GitHub Actions run, not an unperformed local
check. To inspect or play a response on a desktop, submit the frozen request in
the ordinary client/REPL, save only its returned code-fence contents to a Python
file without edits, install Pygame and run that file with a real display.

The increment notes below are historical progress records. Statements such as
“prepared” or “pending” describe that increment, not the current evidence table.

## Runtime and test method

Target CPython 3.12 (CI), Pygame 2.6.1; locally verified with CPython 3.11.
Install and run the environment probe from the repository root:

```sh
python3 -m venv .venv-test
.venv-test/bin/python -m pip install -r tests/python/requirements.txt
.venv-test/bin/python -m unittest discover -s tests/python -p 'test_*.py'
```

The probe sets SDL video and audio drivers to `dummy` before importing Pygame.
It verifies a window surface, drawing, frame presentation, clock operation,
keyboard state, injected quit-event retrieval, and resource cleanup. It is an
**environment probe**, not a generated-game test or proof of playability.
A human two-player display check would require a real display. It has not been performed in this headless environment; the completion evidence below is automated request-to-program and behavioral execution, not a claim of human play-testing.

All future generation acceptance tests must submit this request through
`session.SubmitAsync` → `KnowledgeDrivenGenerationResponder` →
`SequenceInputFactExtractor` → `SemanticProgramPlanner` →
`SequenceGenerationPipeline`, extract the returned Python fence, and execute it
without source edits. Section 5 adds incremental request-derived execution;
Section 6 adds bounded subprocess execution, deterministic input/time, behavior
assertions, and a second interactive request. Do not store a reference game or
patch generated code to make these tests pass.

## Baseline evidence and an important limitation

This is a source trace, not a successful .NET execution: no .NET SDK is available
locally. CI owns the Release build and full .NET suite.

`EnglishLexer` marks sentence-final punctuation. `TryFindMatch` stops at the
first such boundary unless a rule explicitly sets `SearchAllSentences`.
`SequenceKnowledgeBaseLoader.TryGetOptionalBoolean` defaults that flag to false.
The extractor does not otherwise iterate sentences. A source-faithful diagnostic
scan of all 245 Python rules therefore finds only five matching rules for this
request: generation intent (`write`), Python language, program output, and the
two generic JSON-round-trip intent/language cues. It does **not** capture the
24 assignments, eight conditions, or two print clauses later in the request.
An earlier diagnostic claiming 17 firing rules incorrectly crossed sentence
boundaries and is superseded. This diagnostic is not an authoritative runtime
test; Section 4 must add request-path regressions for sentence traversal.

Even after fixing traversal, the scalar mapper requires exactly one condition;
eight independent `when` clauses need ordered block projection. Existing
multi-sentence greeting tests use specialized captures and do not prove generic
statement traversal. Non-optional expression-capture failures abort extraction;
merely enabling cross-sentence matching indiscriminately is not a safe fix.

## Requirement trace: reuse versus missing

Paths below are under `src/Lattice.Core/Generation/` unless stated otherwise.
Each missing capability has an owner in the active plan. No new production
abstraction is introduced by this baseline.

| Request requirement | Existing path to reuse | Actual missing capability / owner |
| --- | --- | --- |
| Python program intent | Python sequence input rules, language selector, shared responder/planner/pipeline | No new route needed. |
| Initialize library, create 640×480 window, construct clock | `ImportRequirement`, `CallRequirement.ApiContract`, planner import/call paths, pack `emit-import` | General request import/API capture (Section 4); reusable Pygame contracts and call values (Section 3). Imports currently arise in specialized serialization/directory projection, not generic import rules. |
| Eight initial bindings, movement and score/reset assignments | Assignment requirements, set-target/value captures, semantic arithmetic, validator name checks, assignment planner/productions | Capture across sentences and preserve ordered scope (Section 4). Generic assignment capture need not be replaced by augmented assignment; that requirement already exists. |
| Continue while both scores < 11 | Boolean normalizer supports conjunction/comparisons | No continuous-loop requirement/validator/planner/header realization (Section 2); enclosing request body boundaries (Section 4). |
| Held W/S/up/down controls | Conditional requirements and expression model; nested planning effects | No key-state/constants API knowledge (Section 3); held-key interpretation and nesting (Section 4). Held keys must be sampled once per frame, not implemented as blocking inner loops. |
| Ball motion and wall/paddle collisions | Binary/unary arithmetic including negation, boolean comparisons including `is at least`, conditional planner | Ordered independent/nested condition projection (Section 4); scalar mapper currently rejects multiple conditions. Execute collision branches in Section 5. |
| Missed ball, score increment, reset | Ordinary assignments and conditionals | Correct per-clause bodies, sequencing and loop-carried dependencies (Sections 2/4); behavioral verification (Section 5). |
| Winner messages and termination at 11 | Output requirements/productions at supported depths; condition model | Correct output ownership and loop exit order (Sections 2/4); boundary execution (Section 5). |
| Black clear, white rectangles/circle, score bars, present | Semantic call plumbing, collection literals, expression renderer | Surface/draw/display contracts and constants (Section 3); ordinary request argument capture (Section 4); rendering checks (Section 5). Pygame accepts lists for size/color/rectangle arguments, so a tuple abstraction is not required. |
| 60 FPS | Arithmetic and API expression renderer hook | Clock construction/tick return contracts (Section 3), frame placement (Section 4), deterministic timing test (Section 6). |
| Close at any time and clean up | Iteration/conditional requirements for event processing | Event retrieval/quit/shutdown contracts (Section 3), request capture and exit semantics (Sections 2/4), injected-quit execution (Sections 5/6). |

### Cross-cutting boundaries

- `SemanticProgram.cs` already has `SemanticApiExpression`; its renderer hook and
  `CallRequirement.ApiContract` plumbing are reuse points, but there are no
  production constructions supplying this request's contracts. Section 3 should
  complete that mechanism, not create a second API emitter.
- Dotted API names cannot simply be passed as function identifiers: pack
  identifier continuation rules and planner `IsValidName` reject dots. Existing
  dotted goal bindings do not remove those gates. Section 3 owns contract-backed
  realization rather than relaxing identifier validation indiscriminately.
- Member/method/subscript semantic constructors exist, but request expression
  parsing does not yet compose dotted/indexed expressions. Section 4 owns this
  gap. Grouping tokens in the pack alone do not establish parser support.
- Existing nested planning, iteration, imports, assignments, outputs and
  conditional productions must be reused. Check depth-specific productions:
  maximum depth is four, augmented assignments support depths 0–3, call prefixes
  0–2, and conditional headers have a narrower existing set. Sections 2/3 must
  test needed compositions and reject unsupported depths explicitly.
- There is no Pygame or game-domain input knowledge today. Add library signatures
  and generic programming language, never a game-name fact, template or handler.
- Python CI previously lacked Pygame. This increment supplies the pinned runtime
  and headless probe. Full generated-game and anti-shortcut evidence belongs to
  Sections 5/6; this document does not claim those sections are complete.

## Section 2 progress: while planning

The language-neutral while model and structural checks landed in PR #598.
PR #599 adds planning through the shared sequence pipeline and Python headers
at depths 0–2, with focused tests for body updates, nesting, unavailable names,
missing pack operations, and zero-iteration scope. The loop can update existing
bindings; names introduced only inside its body are not definite bindings after
it. Its latest implementation CI passed the Release build and full suite.
Request-derived loop capture and end-to-end execution remain unimplemented;
these unit tests do not establish natural-language loop generation.

## Section 3 progress: reusable API values

PR #601 extends the existing contract expression with ordered semantic arguments
and exact pack-declared arity. Dependencies are traversed recursively, unknown
contracts are refused, and assignment/iteration/nested-call composition is
covered by focused tests. Its full CI passed and it merged.

The Pygame contract increment declares library setup, window/clock construction,
events and quit/key constants, surface drawing/presentation, and frame timing.
Contract tests generate and run a small headless library probe through the shared
planner with changed surface names and dimensions. This semantic-tree probe is
only API validation; it does not replace Section 4 request interpretation or
Sections 5/6 game and generalization evidence. Pygame must be installed before
running the .NET tests (`python -m pip install -r tests/python/requirements.txt`);
CI now does that before its full test step.

## Natural window setup increment

Individually captured API parameters use the generic `argument0` through
`argument7` slots, associated with a call by request position and sentence span.
Slots must be contiguous and cannot be mixed with an explicit argument list for
the same call. A declarative default result binding applies only when the request
supplies no explicit result name. Pygame's window-dimensions contract uses this
mechanism for the requested width and height; there is no window or library
branch in the mapper. Tests execute changed dimensions and computed dimensions
through normal sessions. This slice does not establish the remaining timing,
held-input, drawing, and close-action interpretation of the frozen request.

## Explicit timing request increment

Natural `Create a clock` maps to the declared clock API with a default `clock`
binding (an explicit result name overrides it). `Limit frames to RATE frames per
second using NAME` and `Cap frames to RATE frames per second using NAME` map
to the existing tick contract through generic argument slots. The normal result
clause can bind elapsed milliseconds for ordinary arithmetic. Tests exercise
changed rates, computed values, changed names, repeated calls and bounded loops.
This does not yet interpret the frozen request's global frame-rate sentence as
a per-iteration scheduling constraint; that placement remains unfinished.

PR #611 verified natural surface clearing/presentation, including actual changed
color pixels and receiver names through normal-session generated Python.

## Rectangle description increment

`Draw the LABEL as a COLOR rectangle at x X and y Y with width W and height H`
maps to a reusable scalar-dimensions rectangle API contract. The descriptive
label is not interpreted as a game object; coordinates and dimensions are
ordinary expressions with normal dependency checks. The destination is `screen`
for this supported wording. Generic API invocation remains available for other
receivers. Tests check changed colors/state/dimensions and two independently
positioned calls in one sentence using actual response execution and pixels.
No paddle, score, collision, or game-specific generation knowledge is added.
PR #612 verified explicit timing requests; global frame-rate placement remains
pending alongside held-input, circle drawing, close handling and full composition.

## Circle and mixed-shape interpretation increment

`Draw LABEL as a COLOR circle at x X and y Y with radius R` uses a scalar
circle API contract and the same generic argument slots as rectangle drawing.
Coordinates/radius can reference ordinary state or arithmetic. Tests submit
mixed-shape requests through the normal session and inspect circle center,
outside, and rectangle pixels with changed colors, positions and radii.

Input rules can now require ordered `followingMatchTokens` within the current
clause (before unquoted `then` or sentence punctuation). Rectangle and circle
rules use this instead of request-global shape keywords. The generic extractor
does not know about shapes or libraries. PR #613 verified rectangle drawing.
Canonical scheduling, held-input and close handling remain unfinished.

## Keyboard acquisition increment

`Read keyboard state` / `Read pressed keys` invokes the existing declared key
state contract, defaulting to `keys` unless an explicit result name is supplied.
`Read the W key code`, `Read the S key code`, and up/down arrow equivalents
invoke declared constant contracts, defaulting to `key_code`. Ordinary indexing
and conditional semantics then inspect those values. Changed controls and
binding names are tested at interpretation and normal-session execution.
The SDL dummy driver supplies the released-state baseline; deterministic held
input and the canonical held-key action wording still require later work.
PR #614 verified mixed circle/rectangle requests and pixel execution checks.

## Early repetition exit increment

`Leave repetition` and `Stop repetition` project an ordered language-neutral
`BreakRequirement`, leaving the innermost repetition and resuming after it.
The shared validator requires an enclosing iteration and resets that context
inside declarations. Planning now applies a focused early-exit context check at entry, so
direct semantic trees cannot bypass this check; existing detailed planner
diagnostics and supported declaration behavior stay unchanged. Python operations
realize early exit through the shared pipeline at the supported block depths.
Normal-session tests execute changed thresholds, nested loops and collection
iteration exits. This is a reusable prerequisite, not yet natural close-event
interpretation. PR #615 verified keyboard acquisition and result-bound branches.

## Event acquisition and composed shutdown increment

`Read pending events` / `Read queued events` uses the declared event-retrieval
contract, defaulting to `events`. `Read window close event code` uses the
declared quit-event constant, defaulting to `close_code`. Existing explicit
result clauses override these bindings. Tests inject a real Pygame close event
and execute the actual generated response: an event-iteration conditional
updates a prebound outer-loop flag and leaves the inner repetition, the outer
loop stops after one frame, and shutdown is reached. An empty second queue
read independently verifies event consumption. Changed aliases and bindings
are tested. PR #616 verified generic early repetition exit.

This composes ordinary nested requirements, not a close-handler template.
The frozen request's global close-action wording, held-key actions, timing
placement and complete composition are still unfinished.

The composed close probe exposed a planner depth gap: the language pack already
had a triple-indented assignment operation, but generic assignment planning
stopped at depth two. Generic assignment now selects that existing operation
at depth three, allowing prebound state updates inside while/iteration/condition.

## Inline API value interpretation increment

The Python input syntax can declare a contract-reference function name (`api`).
`api('CONTRACT', arguments...)` becomes `SemanticApiExpression`, including when
nested in ordinary indexing, arithmetic, member access or another API call.
The first argument must be a literal contract name; the selected pack still
checks declared contracts and exact arity during realization. Other calls
remain ordinary function/method expressions, and packs can rename or omit
this notation. There is no library or control-specific parser branch.

Normal-session probes check inline keyboard lookup/constant composition in
bounded frame loops with changed controls, variable names and speeds. These
use SDL's released baseline and do not prove deterministic held movement. The
canonical English held-key clauses and global timing/close-action placement
remain unfinished. PR #617 verified composed injected-close shutdown.

## Held-input conditional action increment

`While the W key is held, set ...` (also S, up arrow and down arrow) maps to a
regular conditional requirement whose boolean is an indexed keyboard-state API
value compared with true. It is not a blocking while loop: each containing
frame evaluates the condition once. The action remains an ordinary captured
assignment with request-derived identifier, operator and speed. No game
objects or movement statements are stored in the knowledge.

Generic negative clause lookahead disqualifies only the continuous-loop rule's
held-key occurrence, preserving the outer while loop in the same request.
Tests use the actual normal-session response, first with SDL released state and
then through a test-only input adapter returning the selected held key. The
response source is unchanged and passed separately to compile/exec. Changed
controls/identifiers/speeds must update state twice across two frames. This is
not a manual playability check or full canonical-request proof. PR #618 verified
inline API expression composition. Global timing and close interpretation and
complete game composition remain pending.

## Request-level repetition timing increment

`Run ... at RATE frames per second` supplies a generic repetition-hook fact:
a nullary resource factory, a resource name, a consumer API and a typed value.
Projection requires exactly one top-level repetition, inserts an ordinary API
assignment before it, and appends an ordinary resource/value call to its body.
The shared planner/emitter do not know about frame timing. Knowledge supplies
the Pygame clock/tick contracts, not a program template. Multiple rates, no
loop, ambiguous sibling loops, resource-name conflicts and unavailable values
are rejected rather than silently guessed. The current resource name is
`frame_clock`; a requested binding/reference to it is an explicit conflict.

Normal-session tests execute the generated source with real Pygame timing and
a test-only deterministic clock that verifies one construction and one tick
per iteration with changed rates. PR #619 verified held/released movement.
Canonical close-action interpretation and full composition remain unfinished.

## Notification-driven repetition cancellation increment

`Close the window at any time to quit ...` supplies declared notification
source, signal/member, cleanup API and local-name metadata. Generic projection
composes ordinary requirements: initialize a cancellation flag, inspect source
items before each iteration's work, set the flag on a matching signal, leave
the outer repetition before work when cancelled, and invoke cleanup afterward.
No game-specific names, source snippets or rendering operations are involved.
Exactly one top-level repetition is required; duplicate policies, ambiguous
loops and requested-name conflicts are rejected. As with the existing hook,
cleanup is normal-path cleanup, not exception/finally handling.

Normal-session probes exercise natural loop completion and injected close
signals before frame zero and after one/two frames. The unchanged generated
source executes with a test-only event adapter; assertions verify no cancelled
frame work, one cleanup call, and released Pygame initialization. PR #620
verified global timing. Full canonical composition remains unfinished.

## Full-request controls and changed-value probe

PR #622 verified the exact frozen request tree and unchanged normal-session
response executing three frames with deterministic rendering and close cleanup.
That closes the Section 4 interpretation gate together with the previously
merged paraphrase/changed-value tests; it does not prove all gameplay behavior.

New full-response probes hold W/up, then S/down, then W/down across three
frames, checking both paddles, ball deltas, pixels, presentation count, timing
and cleanup. A changed user request varies dimensions, start state, movement
speeds, identifiers, control directions, timing and API receiver arguments.
The variant explicitly requests drawing API calls for a renamed surface because
the supported natural drawing description currently binds `screen`; it does
not claim unrestricted drawing-target paraphrases. No emitted source is
modified. Collision/scoring, second-program generalization and final
playability remain unverified here.

## Full-request collision/scoring probes

PR #623 verified full-request controls and changed-value execution. The setup,
input and movement slice checkboxes now record that merged evidence. Movement
is per frame at the requested rate, as the frozen request specifies; elapsed
time arithmetic remains independently verified by the timing contract tests.

Fourteen additional normal-session probes vary only the initial-state paragraph
of the frozen request, leaving collision, scoring, reset and winner clauses
unchanged. They check top/bottom bounce and moving-away guards, left/right
paddle hits/misses and direction guards, missed-ball score attribution and
center reset, both winning scores/messages, score-bar width pixels, and cleanup.
A deterministic clock observes state after the generated frame; it never edits
state or source. Non-winning cases close before a second frame; winning cases
must terminate naturally without another event read. These checks are prepared
for CI verification, not yet a manual playability claim.

## Second interactive request: moving shape

Merged PRs #622–#624 establish the Section 5 composition and deterministic
behavior evidence, including both winning exits and score-bar pixels. Section
6's automated headless behavior-test checkbox records those existing tests.
A separate moving-shape test now requests a bounded animation, two keyboard
controls, drawing, timing, presentation and close handling through normal
session submission. Its variants change the shape (rectangle/circle), controls
(W/S versus up/down), dimensions, position, speed, rate and color.

The actual generated responses execute unchanged with deterministic input,
time and close events. Assertions cover three positions, shape/background
pixels, presentation count, single clock allocation, early close and cleanup.
No generation knowledge or production code is added for these requests. This
probe is prepared for CI; anti-shortcut enforcement and final documentation
remain pending, and no human two-player display check is claimed.

## Anti-shortcut regression boundary

PR #625 verified smaller keyboard-controlled rectangle and circle requests with
no production/rule additions. A source/knowledge guard now scans production
`src/` and `knowledge/` files for game-specific identities, route/fact names,
and solution state (including JSON property names and decoded escaped text).
Mutation examples verify representative task routes, facts and partial solution
fragments fail while reusable API/loop/cancellation declarations remain legal.
This is a regression tripwire, not a claim to detect every obfuscated template.

A separate normal-session test removes `that plays Pong` from the full frozen
request and requires byte-identical generated Python, proving the task identity
does not select a stored solution or a distinct route in this tested case.
These new guards require CI verification. Final architecture/evidence review
and completion recording remain pending; manual play has not been claimed.
