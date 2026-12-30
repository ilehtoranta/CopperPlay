# CopperPlay

CopperPlay is a .NET 8 class library for deterministic planning in simulation hosts.
It has no package or project dependencies. The host owns the simulator, actions,
observations, scoring and any final commit. The DLL performs no file, network,
emulator or remote model operations. See [Learning navigation](https://github.com/ilehtoranta/CopperPlay/blob/copperplay-v0.6.1/CopperPlay/NAVIGATION.md) for the local sensory model and offline evaluation.

For checkpoint-based exploration across multiple routes, see the [survey adapter guide](EXPLORATION.md).

See [cold search and outcome recognition](https://github.com/ilehtoranta/CopperPlay/blob/copperplay-v0.6.1/ColdSearch.md) for the experimental replay workflow.

See [encounter learning](https://github.com/ilehtoranta/CopperPlay/blob/copperplay-v0.6.1/CopperPlay/ENCOUNTERS.md) for the limits of object attribution.

## Build and reference

From the repository root, build and test independently with the repository SDK.

```sh
dotnet build CopperPlay/CopperPlay.csproj -c Release
dotnet test CopperPlay.Tests/CopperPlay.Tests.csproj -c Release
```

The test project uses .NET 10. Hosts can reference the packed .NET 8 library with an exact version.

~~~xml
<ItemGroup><PackageReference Include="CopperPlay" Version="[0.6.1]" /></ItemGroup>
~~~

## Checkpoint planning

Use `CheckpointPlanner` when a host can restore an exact checkpoint and try
several input timings locally. A model or human can propose one move, then
`CheckpointTiming.Sweep` varies one hold without another model call.

```csharp
using CopperPlay;

// scope identifies the exact starting state, simulator, controls and recognizer.
// Simulate restores the supplied node and returns a fresh CheckpointTrace.
var planner = new CheckpointPlanner(scope, ["right","take","use"],
    new("hall", []), initialPicture,
    [new("get pass", null, ["pass"]), new("enter", "vault", [])], tail: 10);
var take = new CheckpointMove("get pass", [],
    [new(["right"], 30, 0, 0), new(["take"], 6, 0, 0), new([], 10, 0, 0)]);
var use = new CheckpointMove("enter", ["pass"],
    [new(["use"], 6, 0, 0), new([], 10, 0, 0)]);
var budget = new EpisodeLimits(64, 5000, 40, 4);
while (planner.Step(budget, node => node.Stage == 0
    ? CheckpointTiming.Sweep(take, 0, radius: 16, stride: 2)
    : new[] { use }, Simulate))
{
    // Keep host checkpoints for accepted edges, indexed by planner.Count.
}
if (planner.Solution is int id)
{
    var steps = planner.Route(id); // inputs and expected pictures in order
}
```

### Host contract

* Supply a finite, local menu per node. The planner calls it again on later
  steps. Cache remote proposals outside this loop. Each move ends with a
  neutral observation segment of at least `tail` fields. Include settling time
  before that segment if the effect takes time to appear.
* Every simulation starts from the exact prefix identified by the parent ID.
  Return its initial picture digest and a digest after every input segment.
  Report the current place and complete set of observed facts immediately
  before and after the tail. Return null for an unsafe, moving, ambiguous or
  unrecognized reading. Define places finely enough to distinguish relevant
  positions. Scrolling and model guesses alone are poor evidence.
* A changed view must persist across the tail, with both pictures different
  from the origin. The planner repeats the whole
  move from its parent and requires matching pictures and facts. A host should
  stage any new snapshot privately and keep it only if the step was accepted.
  The root is ID 0. An accepted child's ID is the one-based attempt number.
  Failed attempts leave gaps in `Map`. A changed view can be a detour.
  Only satisfying the ordered goals advances the stage. Completed stages
  stay completed even after spending an item. Require any still-needed
  items explicitly on subsequent moves or goals.
* `Map` lists verified nodes. `Save().Attempts` contains their incoming
  edges and rejected experiments. `Suggestions(id)` offers moves previously
  successful at the same place with the same facts. Trial results belong to
  exact prefixes. Matching views only influence scheduling and suggestions.
  A miss demotes that target in this context. Equivalent held inputs at
  the same prefix are skipped even if relabeled or split across segments.
* `EpisodeLimits` bounds recorded simulations (including replay), simulated
  fields, attempts plus root, and accepted path depth. Both runs must fit
  before a move starts. A miss costs one simulation. A step returns false
  for a solution, exhausted menu or insufficient budget. Cancellation,
  callback errors and replay divergence interrupt without recording a result.
  Hosts remain responsible for external charges and any interrupted work.
* Persist the trusted `CheckpointArchive` from `Save()` alongside host
  snapshots. Use `Restore(scope, controls, initialPicture, archive)` to
  rebuild search state and counters. The scope must cover the exact origin,
  including any hidden state. An archive alone cannot restore the simulator.
  Replay the returned route continuously and independently verify the final
  criterion before committing. A solution only proves the supplied readings.

### Automatic exploration selection

Use `AdaptiveExploration` when the host can compare a private input trial
with a release-all trial of the same duration from the same exact prefix.
It chooses a search strategy from observed responses. No game name or genre
is needed. The existing `StrategySelector` still handles opening-screen
policy in `ScreenSession`. The two can be used independently.

```csharp
// Create once per continuous area. Use the planner's exact scope and crop.
var policy = new AdaptiveExploration(scope, width, height);
// Repeat at distinct checkpoints. Origin identifies the full simulator prefix.
policy.Observe(scope, before,
    new(origin, fields, releasedScene, stableIdleView),
    new(origin, fields, inputScene, stableInputView));

// Menu can ignore mode and return the normal candidates. Specialized
// proposals can also use mode to choose an existing control policy.
bool tried = planner.StepAdaptive(budget, (node, mode) => Menu(node, mode),
    Simulate, policy, coverage: world, destination: Project);
```

Supply equally sized, fixed, row-major scene crops at least 32 × 32.
Exclude the HUD. Use a consistent sampling interval long enough for an
input to act. Pass null for both optional stable views unless the facts
are reliable after a neutral tail. Keep timers, scores and animation out
of these fact sets. The host owns and budgets preview trials separately.
Selection performs no simulations. The optional world and destination
arguments only influence spatial searches.

| Mode | Evidence | Effect on checkpoint search |
|---|---|---|
| Spatial | Input changes camera translation, with agreement between all three views | Uses shared world coverage when supplied |
| Course | A broad response shifts a corridor tracked by `CourseTracking` relative to release | Favors maneuvers that previously reached new views or advanced goals |
| Encounter | Local input responses at different screen positions amid autonomous motion | Favors less tried encounter targets |
| State | Persistent fact sets differ between the paired outcomes | Shares trial counts across places with the same facts and favors less tried interactions |
| Fallback | Weak, conflicting, stale or unproductive evidence | Uses ordinary checkpoint planning |

Use consistent `CheckpointMove.Target` names for maneuvers, encounters
or interactions. The planner still checks prerequisites, failed targets,
goal priority, budget and replay. A specialized menu with no eligible
candidates falls back to the ordinary menu. Supply that menu when called
with `Fallback`. Mode selection alone cannot identify a target, confirm a
hit, generate controls or prove progress.

The last six distinct origins supply one vote each. A mode needs three
votes, a lead of two over any competitor and support from one of the last
two probes. Repeated trials at one retained origin cannot add support.
After three consecutive attempts without a new verified view or goal
advance, the planner tries two ordinary steps. It keeps twelve recent
outcomes. Persist `policy.Save()` alongside the planner and restore with
`AdaptiveExploration.Restore(scope, archive)`. Start fresh at cuts or
changes in observation settings. Use plain `Step` without paired probes.

### Optional world mapping and exploration coverage

Use `WorldCoverage` for games where a cropped viewport shows one stable
2D world at a fixed scale. Keep using `Step` alone for menus, perspective
views, strong parallax, wrapping worlds or games without useful scenery.
The host opts in per area. Keep separate maps across cuts and teleports.
Semantic memory records evidence about actions. This grid shares spatial
observations across branches while keeping their facts and checkpoints separate.

```csharp
// Use the planner's scope. Include crop and observation settings in that scope.
var world = new WorldCoverage(scope, "courtyard", width, height, cellSize: 24);
world.Start(scope, 0, initialPicture, initialScene, initialFeet);
// After an accepted checkpoint, supply the parent crop, closely spaced
// intermediate crops and the child's crop. Skip descendants of failed links.
bool mapped = world.Track(scope, parentId, child.Id, child.Picture,
    samples, verifiedFeet);
if (mapped)
{
    var possibleExits = world.Frontiers().ToArray();
}
// Project returns a candidate destination in pixels relative to the source
// viewport, possibly outside it, or null when the outcome is unknown.
planner.StepWithCoverage(budget, Menu, Simulate, world, Project);
```

* Each crop is a row-major `int[]` of identical dimensions, without fixed
  borders or HUD. Automatic tracking requires at least 32 pixels per axis.
  Supply enough samples to retain at least half the view on each axis
  between samples. Tracking checks the parent raster, bidirectional camera
  agreement and matching texture across the overlap. A false result adds
  nothing. Retry with closer samples or start a separate map. Even strong
  matches can drift or alias on repeating scenery.
* If the host already uses `View.Align`, call
  `world.Observe(scope, id, parentId, picture, view, verifiedFeet)` for each
  aligned view, with a null parent for the root. Use a fresh map name on
  alignment failure. Only anchors with saved raster digests support `Track`.
* Each registered checkpoint credits one view to every cell the crop touches.
  Intermediate samples only bridge motion. Supply a local player point for a
  verified safe arrival, or null for camera evidence alone. `At(id, point)`
  reports a cell's view and arrival counts. `Frontiers()` lists four-way
  neighbors of reached cells without an arrival. Walls and hazards can be
  among them. No path, item or goal is inferred.
* `StepWithCoverage` favors less visited restarts. It breaks remaining
  ties by sampling view counts at nine points across each viewport, even
  without a player detector. The optional `Project` callback ranks projected
  destinations after prior failures and goal priority. Unseen cells come
  first, followed by seen but unvisited cells. Projections are ignored at
  checkpoints without a verified arrival. Eligibility, budgets, replay
  and goal checks are unchanged. Keep supplying the planner's exact node
  IDs and picture digests. Register new anchors only after acceptance.
* Persist `world.Save()` alongside the matching search and host snapshots.
  `WorldCoverage.Restore(scope, mapName, archive)` rebuilds the grid from
  trusted anchors. Store or regenerate the parent crops separately.

### Object discovery and interaction learning

`ObjectDiscovery.Find(scene, later, width)` groups neighboring uncommon
colors into compact patches. Pass two separately captured, aligned crops
without the HUD, using the same fixed pixel scale. A patch must match
exactly in both. The result contains up to 32 candidates ranked by rarity,
density and repetition. This can pick up signs, decoration and stationary
characters. Common colors, animation, occlusion and changing lighting can
hide real objects. Use this alongside `VisualMemory` for moving tracks.

`ObjectStudy` associates candidates with checkpoints and tests which
inputs affect them. Use a single continuous map per study. Keep the
planner's exact scope, node IDs, controls, scene crop and tail length.
Include the observation settings and inventory reader in the scope.

```csharp
var study = new ObjectStudy(scope, world.Map, width, height, controls, tail);
var patches = study.Observe(scope, node, world.ViewAt(node.Id), scene, later);
// Called for each patch. ApproachMenu offers feasible input sequences.
// The segment index identifies the interaction to omit in the control run.
IEnumerable<ObjectProbe> Menu(ObjectPatch patch) =>
    ApproachMenu(patch).Select(move => new ObjectProbe(move, Segment: 1));

while (!study.Suggestions(scope, node).Any() &&
       study.Step(scope, node.Id, scene, experimentLimits, Menu, RunTrial)) { }
planner.Step(searchLimits, n => study.Suggestions(scope, n).Concat(OrdinaryMenu(n)),
    Simulate);
```

* Register each checkpoint once. `Sites` combines exact shape and world
  position across branches. For a fixed room, supply a `View` with its
  own map name and zero offset. Reset the study across unrelated areas.
* Use `CheckpointTiming.Sweep` to vary an approach. The study tries
  different controls before more timings of the same interaction. It
  prefers a previously linked trigger for the same shape and facts on
  ties. Whole routes are offered only at their original checkpoint.
* `RunTrial` restores the exact node for every simulation and returns
  `ObjectTrace` with the full checkpoint trace and two scene crops,
  immediately before and after the neutral tail. Picture digests must
  include the HUD. Report stable inventory or switch facts in both views.
  Return null views for unsafe or unreliable readings. When names are
  unknown, include a fact such as `"left-slot/" + ObjectDiscovery.Slot(icon, w)`
  for each fixed icon crop, including its initial appearance. Exclude
  counters, timers, damage flashes and other unrelated changes.
* Each experiment runs the move and the same move with the selected
  segment replaced by an equal-duration release. Both branches must
  replay exactly. `EpisodeLimits` must allow depth one, the root plus
  one node per experiment, and four runs including all fields for every
  pair. Budget observation captures, interrupted runs and the planner
  separately. Cancellation or divergence records no result.
* A `Linked` result requires a stable fact change absent in the control.
  The selected patch must remain visible there and be the only candidate
  with a persistent localized change under input after camera registration.
  A local change alone, multiple affected candidates or an unlocalized
  inventory change cannot supply a route. An association can still be
  misleading, for example when an interaction covers the object. Independently
  check the meaning of the observed facts before claiming a goal.
* `Trials` records attempted inputs, affected patches, and added and removed
  facts. Keep the trusted `Save()` archive alongside the planner and restore
  with `ObjectStudy.Restore(scope, mapName, controls, archive)`. Restore the
  original crops from the host. The archive stores no images.

## Example

```csharp
using CopperPlay;

// A small state graph. The fast-looking branch is a dead end.
string[] Actions(string state) => state switch
{
    "start" => ["rush", "prepare"],
    "prepare" => ["align"],
    "align" => ["finish"],
    _ => []
};

var result = BeamSearch.Run<string, string>(
    start: "start",
    actions: Actions,
    advance: (_, action, token) => action,
    evaluate: state => state switch
    {
        "rush" => new(5),
        "prepare" => new(-1),
        "finish" => new(1, BranchStatus.Goal),
        _ => new(0)
    },
    limits: new(MaxDepth: 3, BeamWidth: 2, MaxSimulations: 12),
    stateKey: state => state);

if (!result.Found) throw new Exception(result.Stop.ToString());
Console.WriteLine(string.Join(" -> ", result.Candidate!.Actions));

// An interrupted wall, with a way around its lower end.
int[] pixels = new int[160 * 96];
for (int row = 0; row < 64; row++)
    Array.Fill(pixels, 1, row * 160 + 80, 8);
var map = RouteMap.Observe(160, 96, pixels, pixels, pixels);
var route = map?.Plan(new(42, 34), new(130, 34));
if (route?.Open is not { TargetCellReached: true, DirectObstruction: not null } path)
    throw new Exception("No detour detected.");
foreach (var point in path.Waypoints) Console.WriteLine(point);
```

## Search contract

- Generate ordered choices for each state. Return a new state from each transition.
  Treat parent states and action values as immutable. Prefer compact values, replay
  prefixes or handles into a host-owned store. The host disposes its own resources.
- The initial state is evaluated before any transitions. Higher finite scores rank
  siblings and cousins at the same depth. Ties follow discovery order. Lower scores
  than the parent are allowed. A dead end is never expanded. The first explicit
  goal wins, even with a lower score. This bounded heuristic can miss solutions.
- MaxDepth counts actions, BeamWidth limits retained nodes per depth and
  MaxSimulations counts transition callbacks including dead ends and duplicates.
  A callback may run several simulations. Bound their cost in the host too.
  Supply a cancellation token and check it inside expensive callbacks.
- Only use stateKey when equal keys imply equal scores, goals and future choices.
  Include hidden resources, timing and history where relevant. A matching image
  alone is insufficient in many simulations. Keys use ordinal string comparison.
  Expanded states and equal siblings are skipped. Pruned states can re-enter.
- Check Found before using a candidate. On a limit or exhaustion, Candidate can
  be null or a high-scoring exploratory path. Verify a winning path by replay
  before changing the authoritative state.

## Strategic exploration

Call `map.Discover(origin, attempts, radius)` to propose places to
investigate. Supply failed `StrategyAttempt` values from one state in
chronological order. Methods are host-defined strings. Choose a positive
pixel radius and optionally supply an exclusion predicate for known
interface or pointer locations. The result gives candidate positions,
evidence types, nearby approach cells and path lengths in grid steps.
Treat these as spatial hypotheses requiring validation in the host.

`Exploration.Stalled(attempts, radius)` identifies the latest method
repeated within the radius on both axes. The host chooses how to revise
its plan and when to reset history. No game-specific objects or goals
are built into these functions.

## Route contract

Pass three ordered, row-major colour buffers of the same size, with dimensions
divisible by four. Use one integer per pixel and consistent colour encoding.
The library compares exact values. A static map can reuse the same input three
times. Observe copies its evidence. A scene cut can return null. Plan can also
return null for an unreliable background or an invalid origin or target.

Coordinates start at the upper left and increase rightward and downward.
Surface follows contiguous support to each side. Each subsequent transition
is hypothetical. Open uses straight-line checks and four-neighbour search.
TargetCellReached describes grid connectivity. Truncated indicates more than
eight waypoints were needed. Test collision and movement rules in the host.

## Search across private attempts

`EpisodeSearch<T>` owns a bounded search tree. The host owns the simulator,
the opaque replay positions, any advice or independent review, and all
publication. The library uses the same decision code in the timed test
panel and the Amiga host. No game-specific vocabulary is required.

1. Call `Start` with visible facts, potential objective signals and the
   observed conditions. A signal names something worth checking.
2. Call `Next` with limits for transitions, simulated time, positions and
   depth. A negative index means stop. If the request is null at a valid
   index, provide its legal `Choices` and optional `Advice`, then call again.
   An empty menu means no available action at that position.
3. Restore the requested parent and run the input sequence privately.
   Compare it with a same-time omission. Pass `Observe` the visible
   facts, matching baseline facts, activation-only evidence, a picture
   identifier per input, elapsed time and total simulation cost. Reserve
   enough work for all copies before starting. Check host cancellation
   between decisions and inside long simulations.
4. Use `Objectives(index)` to compare support and counterevidence for
   predicted effects in the conditions at that position. Omit the index to
   list all groups. `Controls()` summarizes each control and target pair.
   `Evidence` scopes direct comparisons to matching observed conditions.
   Keep the target identity stable across reliably aligned views. Changing
   a description alone must not create another action.
5. For a `Candidate`, reconstruct `Route` in a fresh host and independently
   review the original goal before committing. A candidate, learned effect,
   or high exploration score does not establish completion.

The search prefers novel consequences, credible predictions and earlier
arrivals. It retains slower and apparently neutral alternatives. Matching
pictures can hide different deadlines or resources. Nodes are identified
by exact history and are never merged by picture alone.

### Remembering successful and failed routes

The ordinary two-argument `ColdSearch<T>` constructor starts without lessons.
For assisted search, reopen a `LessonLibrary` using the host's game and control
configuration fingerprint. A `LessonContext` also requires the exact opening
snapshot fingerprint and objective. Include prerequisite history, held controls
and hidden simulator state in the opening identity. A screenshot is insufficient.

```csharp
// The host supplies saved bytes (null on first use), fingerprints and observations.
var lessons = saved is null ? new LessonLibrary(scope) : LessonLibrary.Open(saved, scope);
var context = new LessonContext(scope, originId, objective);
var tree = EpisodeSearch<InputSegment>.Start(observation);
var plan = new ColdSearch<InputSegment>(tree, new(openingPicture), lessons,
    context, SequenceSpec.Key);

// Use Next, tree.Observe and plan.Record as usual. Then check a terminal branch.
var proof = new LessonProof(sourceId, check, Limit: limitation, Next: nextTest, Cue: cue);
if (plan.VerifyAndLearn(id, proof, replayApplied, confirmOutcome))
    SaveAtomically(lessons.Encode()); // host callback

var history = lessons.Find(context);
```

For other input types, supply a stable, nonempty key for every actual input.
Include the device, held controls, duration, pointer motion and any other
execution parameters. Version the game scope if input semantics change.
Use `GameMemoryScope.Fingerprint` for the scope and origin.

- `replayApplied` starts a fresh simulator at the exact origin, executes the
  supplied `T[]` continuously and yields a `ColdStep<T>` per input with the
  **applied** input and resulting picture digest. Build it from the execution
  trace. Echoing the requested inputs hides dropped controls and timing errors.
- `confirmOutcome` independently checks the recorded goal or explicit failure
  on that replay. It runs only after every input and picture matches. Decline
  uncertain evidence. Cancellation, budget exhaustion and suspected stalls
  alone cannot teach a failure. Verify each eligible failure separately.
- Give each verification a stable source ID unique within the game, such as a
  recording ID plus node number. Keep the native recording with the host.
  Lessons store decision labels, input and observation fingerprints, elapsed
  fields and the proof, with optional cue, limitation and next test.
- `VerifyAndLearn` returns true for newly stored evidence. It does not publish
  a result or authorize a live action. New evidence is visible to the next
  search. Reopening the library restores the history, including counterexamples.

Recall only reorders legal choices. A matching success favors the next step
while the prior inputs, pictures, timing and conditions still agree. A confirmed
failure defers its final decision at that exact prefix until alternatives run out.
Shared setup actions stay available. Conflicting verdicts give no preference,
and repetition cannot multiply a vote. Search limits and fresh goal checks apply.

The library keeps up to 128 successes and 128 failures separately, with up to
512 decisions per route and a 4 MiB archive limit. Oldest entries in the same
category expire first. Save the returned bytes atomically and serialize writes
in the host. `Open` rejects a damaged archive, different game or unknown version
with `InvalidDataException`. Keep the prior file for recovery.

### Learning spatial outcomes

When surveying a position, attach optional `Routes` using
`RouteMap.Synthesize` for each tracked target. Supply the same target ID as
the corresponding experiments, its raster position and drift, the aligned
view, the discovered landmarks and optionally the previous plan. Replan
at each survey. The stages describe an open-space detour and approach.
The map cannot infer the actual collision rules or confirm a destination.

For each matched omission, pass delayed residual pixels to `ChangeRegions`
after masking the interface, immediate differences and camera travel.
Intersect regions across omissions before calling `Read`. Attach the
result to `TrialResult.Change`. Hosts with tracked objects can instead
supply their observed and omitted positions directly. Use the same
coordinate frame and time interval for both. Compact residual centres
are approximations that can conflate nearby objects.

`Progress` compares the two distances to the next waypoint and gives
partial credit for an edit near a barrier. `Forecast` transfers measured
offsets between nearby targets on the same aligned map with matching drift
signs, control and timing. Misses dilute the estimate. Repeated inputs
and pairs on a stalled route lose priority. `PriorForecast` captures the
estimate before incorporating a trial. These scores affect ranking only.

### Continuous controls

For each legal button, direction or simultaneous combination, call
`Window(index, control, target, channels, pulse, limit)` with the device's
short press and maximum hold in simulator fields. Use unique channel names
per device and consistent names across combinations. Supply the short press
and the proposed duration as distinct menu entries. Set `Experiment.Hold`
to the actual fields and channels for each entry, and `Experiment.Window`
only on the entry matching the proposal. The host still checks legality,
remaining time and replay cost.

Matched effects extend a hold up to the device cap. A missed longer hold
or negative waypoint result shortens it. After three responsive repeats,
a brief adjustment retaining a channel can outrank another long hold.
Only one window executes before the next observation. Scene changes and
reviews restart probing. Older positions without hold data start fresh.
An effect may be animation or an adverse change. Duration alone does
not demonstrate progress.

### Recovering from stalled experiments

The host can propose a setup with `RestoresControl = true` after measuring
that a missing input method returns on a private copy. Supply the actual
setup inputs. They consume the normal decision and simulation budgets and
must replay exactly. Rebuild the legal menu from the resulting position.
Restoring an input method alone does not count as a world effect.
The next search step requests a survey of a newly restored position.
When the survey exposes additional controls, the recovered position
inherits its parent's effect priority. Fallbacks remain ordinary
candidates at the original position.

Use `Next(limits, out request, identify)` to define a stable control
identity across target and timing variations. By default the identity
is `Experiment.Control`. Return null from the selector to exclude a
setup, wait or navigation action from control coverage. Changing the
identity does not merge actions or prune their histories.

Every third non-recovery experiment reserves a turn for the best eligible
untried control across the recorded menus. If none is available, normal
ranking applies. Restoration takes precedence over coverage. The set of
tested controls comes from recorded experiments, so it survives resume
without another file. A control that only changes selections or counters
gradually loses priority. Observed effects that support the current goal
or a prediction receive more weight than activation alone.

A silent trial counts against an explicit `response` prediction. It leaves
predicted downstream effects unresolved when activation was never seen.
Two silent trials of the same control, target and timing under matching
conditions reduce the priority of further attempts. A different timing,
control or context remains eligible for an independent test.

After four ordinary decisions without a new effect on
the route, the search favors earlier productive forks with unused actions,
especially where a previously responsive control is missing from the
current menu. Activation and recovery do not reset this count. This
changes ordering only. Delayed actions, alternate
histories and the independent completion check remain available.

### Planning across decisions

`Plan(index)` reconstructs a route's pending prediction, latest observed
milestone, ordinary steps since a change and advance count. It derives
these from stored actions, advice and observations, including after JSON
restore. An attempted prediction for a world effect can survive neutral
setups and an alternate timing on the same control and target. Two
unsuccessful tests or six decisions retire it. A newer competing test can
replace it. Recovery carries the plan through. Review or scene boundaries
reset it. An observed effect can anchor a sequence without model advice.
The claim is descriptive. Only the measured effect is marked reached.

The search gives a new continuation up to six ordinary steps of extra
priority after a distinct effect. It prefers complementary controls with
observed effects, and discounts the bonus with distance from the change.
Coverage and the host's limits still apply. The plan does not infer a win.

`CameraMotion.Detect` estimates integer translation from distinctive
patches spread across the view. `Compensate` expresses a new raster in
reference coordinates so a host can compare overlapping areas. It leaves
both source arrays unchanged. A zero shift also represents insufficient
evidence. Repeating patterns, zoom, parallax, large moving objects and
subpixel shifts can make alignment unreliable.

### Offline challenge suite

Run the tests with a new seed after fixing the search rules. Record the
seed and limits for reproducibility. The seed belongs to the test host.

```powershell
$env:COPPERPLAY_TEST_SEED = '1109523'
dotnet test CopperPlay.Tests/CopperPlay.Tests.csproj -c Release --logger 'console;verbosity=detailed'
```

Four variants each stress remapped controls, decoys, delayed responses,
moving timing windows, resource limits and a combined task. The host
keeps the wiring and win oracle private. It checks feasibility separately,
then grades the exact replay of the route found from observations. Each
case starts cold with a maximum of 512 transitions including matched
omissions, 4,096 ticks, 257 positions and depth 12. Eight additional
endings test that ambiguous or failed reviews prevent publication.
These are variations of a small simulator. They do not measure performance
on unrelated games or the reliability of a live visual model.

### Predictive control

Use `PredictiveControl.Measure` on three equally spaced, equal-sized
integer rasters. The interval is measured in simulation fields. Speed
is median tracked patch travel per field. X and Y are median velocities
over the last interval. Stability measures velocity consistency across
the two intervals. Four unique local tracks are required for scoring.
A stationary raster, repeated patterns or a cut may leave no estimate.

Use `PredictiveControl.Evaluate` to compare each candidate with a matched
idle estimate. Supply an optional direction in raster coordinates when
the host has established one. Without one the planner checks continuity
against stable idle motion. Advantage is bounded, and uncertain or risky
motion requests earlier feedback. Estimates describe the picture. They
can reflect background scroll or unrelated animation.

Attach the idle and candidate records to `Position.Previews` before
searching a menu. Each counts as one simulator copy. Include the fields
consumed in `SurveyFields`. Offer short inputs so the planner can react.
Previews influence ranking only and cannot establish completion.

### Separating local motion from scenery

Use fresh estimates from `Measure` for the action and same-time idle
branch when calling `Evaluate`. The estimator subtracts dominant shifts
spanning a broad portion of the image in each interval. Broad residual
flow cannot earn acceleration credit in the automatic comparison.
The comparison projects shared distinctive patches onto their own idle
directions. ForwardGain is normalized relative motion. Drift measures
the transverse component. Loss of consistency, sharp slowdown or high
lateral movement can trigger a shorter feedback recommendation. A turn
can be intentional, so instability is a warning rather than a verdict.

The track data is transient. Store the returned preview or `Summary()`
after comparison. Summaries and caller-supplied estimates without track
data use the aggregate scoring fallback. Supplying a desired direction
uses the explicit heading comparison. Exact patch matches can disappear
during rotation, zoom, animation or occlusion. An unmatched automatic
comparison carries no positive speed evidence. Aligned motion does not
identify a player or prove goal progress.
The automatic comparison requires at least four matches covering at least 5% of the larger moving track set. This conservative heuristic can miss useful acceleration.

## Dashboard and object observations

Call `VisualMemory.Empty.Observe(pixels, width)` on a packed row-major
integer frame. Pass recognized numeric rectangles as `Indicator` values
with kind `number` and an optional camera shift in image pixels. Keep the
returned snapshot per branch and reset at scene boundaries. Use a constant
image size. Supply the same parent to both branches of a control experiment.

Horizontal and vertical readings count occupied pixels along a framed
strip. Detection assumes a uniform surround matching the unfilled region
and a contiguous fill. Numeric fields match by either aligned edge.
Samples count observations and Changes counts value transitions.
Missing readings expire after two missed observations.

Object IDs are local to a branch history. Each represents one connected
colour region. X and Y are centre coordinates and Dx and Dy are estimated
pixels per observation after camera compensation. Matching uses position,
velocity, colour, size and mutual uniqueness. The 64 largest eligible
regions compete for 32 track slots. Clutter, animation, rapid movement
and ambiguous crossings can fragment identities or displace missing tracks.
A sprite can produce multiple tracks. Static scenery can also persist.

`parent.Compare(preview, actual, idle)` reports differences for established
fields and tracks measured in both branches. A gauge may represent any
resource. Neither its direction nor a tracked object's role is assumed.

## Audio observations

Use one `SoundProbe` per simulation branch. After each field call
`Add` with that field's signed 16-bit interleaved stereo PCM, then call
`actual.Compare(omitted)` with one or more aligned controls from the
same parent. Use the same sample rate and field duration across branches.
The host uses 48 kHz. Each field needs at least 128 stereo sample pairs.
Incomplete trailing blocks are ignored. Only eight band levels per field
survive capture. Raw audio never enters the search archive.

The detector looks for a sudden rise and decay across seven Haar detail
bands and a low-frequency residual. It checks the input against every
omission, then checks for similar onsets shared by all branches. It
keeps up to four cues per probe, prioritizing input differences.
Field numbers start at one. A field beyond the input's elapsed time is
a probe into a possible future. A shared event is useful context even
when it has no visible source.

Store cues in `TrialResult.Sounds` and `ControlPreview.Sounds`.
`EpisodeSearch.Sounds()` reconstructs up to 128 similarity groups from
the saved trials, excluding control recovery. Similar normalized spectra
can share a group at different volumes. Each parent supplies at most
one directional vote per group. The evidence includes controls, world
changes and shared observations. Only route gain or a matching played
trajectory can supply a directional vote. Repeated, consistent evidence
can adjust branch and preview ranking by at most one point each. Shared
sounds and unseen groups contribute zero. A sound never proves completion.

This is a transient detector, not a sound classifier. Music beats,
changing engine pitch and overlapping effects may alias. Quiet, long or
late events can be missed. Group identity is scoped to the episode.

## Consequences and automatic recovery

Call `EpisodeSearch<T>.Consequences()` for the event position, the later
observation that supports it, the proposed restart position, the sign
and the supporting evidence. Positions are indices within the current
episode. The library reconstructs this information from the archived
tree. Removing a branch removes its evidence.

Three observations can change the plan.

* Relative displacement toward or away from a route stage is measured
  against an omitted input.
* Four actions without a world effect combined with two control
  repairs suggest that regaining access to controls did not restore
  useful interaction.
* An indicator previously responsive to different inputs can stop
  responding. The detector compares the spread between control
  previews and idle at the same field on screen. It requires two
  earlier responsive menus and two recent measurable menus within
  three observations, different targets and little movement in the
  reading. It checks up to 14 positions on the same path. A return
  to at least 60% of the earlier range suggests renewed response.

A loss of response is a hypothesis. A completed task, a saturated
meter or a quiet interval can produce similar readings. Either gauge
direction is allowed. A missing measurement is unknown.

The search tests an unused alternative from the suspected fork or
one of three nearby ancestors. A late survey can still trigger a retry
within six search positions. An individual fork receives at most one
forced retry. The simulator executes it under the usual limits. Earlier
branches remain available. Direct action evidence is pooled by control,
target and timing with one vote per parent. A net two votes adjust
future rankings. Coincident sound events can also acquire directional
evidence. Neither observation changes the completion criteria.

The search requests a fresh menu after a retry. If measured controls
retain at least 60% of the earlier response range at the same fork,
the planner gives that branch a one-decision preference. This tests
whether the alternative is viable. It cannot certify route progress.

## Verified practice

Use `PracticeJournal.PlanProgress` to rank safe actions by how much objective
progress remains after a confirmation interval. The optional release check
rejects delayed losses. With neutral follow-ups, `ScheduleProgress` can divide
a stalled move into two fresh decisions within the same simulation budget.
See the safe progress examples in `ENCOUNTERS.md` for the host requirements.

Use one `PracticeSession` per uninterrupted training run. Derive a scope with
`GameMemoryScope.Fingerprint` from the exact game, configuration, objective,
origin and progress scale. Each `PracticePoint` carries a simulator digest,
elapsed ticks, an ordered progress estimate (higher is better), and an optional
map region. A score or a screenshot cannot serve as a digest.

```csharp
var session = new PracticeSession(scope, origin, stride: 8);
var budget = new PracticeBudget(Deadline: 2400, Reserve: 160);
var restart = session.Begin(scope, budget);
if (restart is null) return;
// Restore the selected episode's journal through restart.Point.
PracticeFrontier.Check(restart, restoredField, restoredDigest);
var effort = session.Effort(scope, observedPrefix, stalled: 0, recentLosses: 0);
// Simulate on clones. After playing, independently replay from the origin.
// Both lists include the full prefix, restart and terminal observations.
session.Verify(scope, observedPath, replayedPath, margin: 32, confirmedLoss: lostLife);
```

The host keeps journals indexed by episode (zero is the origin), enforces
the runtime budget and verifies inputs and outcomes in its simulator.
Call `Cancel` on an interrupted attempt. `Verify` checks matching observations
but cannot prove that the host actually performed an independent replay.
Only confirmed losses train `DangerMemory`. A timeout, veto or ambiguous result
is not a confirmed loss. Enable `sharedClock` only for comparable elapsed times
from the same origin. The returned effort is a search suggestion.

* `ScreenSession` accepts RGB frames, permitted input names and a host-defined
  cadence. Use `Applied` for delayed acknowledgements. Credit a transition
  only after a complete confirmed interval. Include `@click` to allow a
  detected UI target and read `Target` for its coordinates.
* `PlaceIndex`, `MapFeedback` and `LandmarkForecast` match recent observations
  against a reference and identify the next annotated region. `MotionRunDetector`
  and `MotionRunMap` compare accumulated signed motion across variable speeds.
  Visual similarities can guide exploration but never authorize a restart.
* `SuccessfulMoves` and `AdaptivePlanner` propose digital holds from scoped
  demonstrations. `PracticeDecision` accepts a delayed option index once per
  simulated batch, limited to its two leading safe options. Recheck the
  actual anchor and execute only the corresponding original simulated plan.
  Discard an invalid decision or an empty safe set. Keep a separate decision
  per batch. A stale preference falls back to local ranking.
* `PracticeFrontier` retains verified alternatives. `RoutePortfolio` interleaves
  independent searches. `RouteAcceleration` tests shorter control sequences.
  `MilestoneSearch` compares splits and suggests input ranges for simulation.
  `RecoverySearch` ranks sustained progress across several windows.
  These lower-level components accept independently verified paths only.
  Continue using `ProgressGraph` for durable outcomes and objective selection.
* `FailureMemory.Encode` returns bounded versioned bytes. Persist atomically
  in host storage and restore with `FailureMemory.Open` in the same scope.
  In-progress decisions and pending transitions remain local to the session.

## Feedback between model decisions

The development package advertises `CopperPlaySupportsFeedbackControl`.
A model can choose a target and a menu of maneuvers for a whole stretch of
play. The host samples the guest once per field and retains ownership of
execution, cost accounting and replay.

* `PursuitTarget.Steer` projects the observed position using the displacement
  expected from the current steering input after release. Supply momentum
  in position units per field. A positive result requests motion towards
  larger coordinates. The deadband includes both boundaries.
* `BendProfile.Ahead` projects distance at the current pace and looks up a
  previous attempt's signed curvature. A strict majority of the observations
  for a unit of distance must agree. Keep each profile within one course
  and freeze it for the duration of a retry so every trial has the same
  information. The build flag is `CopperPlaySupportsBendProfile`.
* `StepController.Next` maintains a momentary command until the observed
  level changes or the hold times out. Both events force a release before
  retrying. Use separate instances per actuator. Call `Fork()` alongside
  a simulation snapshot to preserve a pending press or release delay.
* `RolloutSearch<TState>` takes an ordered menu of up to 64 candidates.
  The host simulates each candidate from the same immutable parent and
  returns a scored child or null for a rejected trial. Higher scores win,
  ties favor the earlier move and a terminal child ends evaluation. The
  stopping predicate sees the number tested in this call and best score
  so far. Rewind restores one parent and excludes the selected action and
  rejected actions there. Runners-up remain eligible for re-evaluation.
  Keep the menu order and simulation deterministic at each parent.
  The history bound limits retained parents. The host still needs limits
  on trials, fields and model requests.

A selected rollout describes a prediction. Check its input history by
replaying from the original guest and compare the resulting state before
accepting the recording. Establish game completion separately.

## Predict while playing (experimental)

`AheadPlanning<T>` lets a host plan toward the next input boundary while
its current committed macro is being executed. It is not a faster model:
latency is hidden only when prediction and planning finish within an
already justified stretch of play.

1. On the host decision thread, copy the current complete simulator
   state and the necessary model context. Identify the edition,
   execution revision, current field and full authoritative state.
2. Call `TryStart` with the current committed macro. The prediction
   callback advances only the isolated snapshot by that macro's exact
   fields, then returns its full endpoint identity and immutable
   observation. The planner consumes that observation on a worker.
   Do not send the simulator snapshot, state hash or proprietary
   memory to a remote model. The host owns request budgets and consent.
3. Execute the current macro normally. At the exact endpoint call
   `Poll` with the live state, legal controller inputs and remaining
   field budget. A Ready result is only a candidate, consumed once:
   run the normal host checks (mutually exclusive controls, terminal
   state, visual/goal review, budget) before committing it.
4. If Pending, pause at the boundary and await `Completion`, or
   invalidate and fall back to ordinary planning. Do not blindly wait
   or advance beyond the boundary while using the stale answer.
   Unavailable, Invalid, Failed and Stale also use ordinary planning.
   Cancel and increment the revision on any human override, rollback,
   reset or objective/configuration change. Never apply a stale result.
   A cancelled provider must actually finish before another prediction
   job may start. Settle its usage through the existing host ledger.
5. On each accepted candidate, repeat the process. Do not add automatic
   release fields at joins; preserve complete held input state.

The host must serialize live state access, snapshot creation and
candidate application on its own decision thread. A frame image alone
is not sufficient for an endpoint match. Speculation requires a
deterministic private simulator or equivalent exact replay proof; if
the host cannot supply this, do not enable this path. This library API
does not by itself enable the feature in the CopperScreen UI. It has
no game-specific assumptions, model/network dependency, or automatic
inference retries. Its tests use a deterministic sample host.

## Persistent strategic objectives (experimental)

GoalHierarchy separates the fixed user objective and its success criterion from a medium-term milestone and short tactical intention. A host may use a slower strategist when ReviewRequired is true and a faster controller between reviews. GoalHierarchy retains the bounded verified history; change strategy after verified achievement, loss, three stagnant attempts or eight attempts. Reconsider explicitly when no viable plan exists. StrategicPlanning.Select compares equal-duration independent simulator branches from the same exact anchor and revision, prioritizing safe milestone progress over other visible improvement. Unknown safety can be enabled for bounded exploration; confirmed loss cannot win. Before Commit, verify the actual full endpoint matches the selected trial. A milestone requires separate observed evidence, not merely a high speculative score. The host owns the models, budgets, simulation, actual state and evidence collection; no game-specific policy or remote service is built into this library.

MacroDiversity builds a bounded equal-time digital control menu from supplied legal combinations, model suggestions and recent failures. It compares field-weighted Jaccard distances between held sets, ignores mere segment formatting, includes a neutral comparator, and chooses additional distinct phased alternatives. HorizonEvidence combines early and late risk conservatively, credits the late result rather than a transient peak, and never hides an early loss. StrategicPlanning uses a caller-supplied bounded novelty score only to break ties after safety, milestone and progress. Mouse deltas require the host's own comparator; this feature does not synthesize them.

### Risk in both searches

A non-null rollout defaults to host-confirmed safety for compatibility. Explicitly
set Risk to StrategicRisk.Unknown when evidence is incomplete. Advance ignores
unknown results. AdvanceWithRisk and StrategicPlanning.Select allow them only
with exploreUnknown enabled, behind safe choices and never as proof of completion.
Loss always excludes a candidate, even with a high score or terminal flag.
