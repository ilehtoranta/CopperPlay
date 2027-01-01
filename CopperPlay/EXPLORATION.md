# Exploring a checkpoint tree

Use `CopperPlay.Survey.CheckpointExplorer` to choose which saved position and exit to try next. The host owns the emulator, persistence, budget and execution. The explorer makes no model calls.

Implement `ISurveyAdapter` with a stable game fingerprint, cropped width and height, grid size, and three methods.

* `HorizontalMove` maps negative and positive directions to game controls. Return null to disable automatic side-view proposals. Supply other interactions or directions as scene targets.
* `Tried` examines a direct child's input and state to decide whether that action tested the exit.
* `Guide` translates the source, exit and previous assignment count into instructions for the host.

```csharp
var explorer = new CheckpointExplorer(adapter);
foreach (Scene scene in observations)
    explorer.Map(scene);

var ticket = explorer.Pick(episode, latestCheckpoint);
if (ticket != null && TryQueue(ticket.Id, ticket.Aim))
    explorer.Record(ticket);
```

Use unique nonnegative IDs, a negative parent for roots, and row-major RGB pixels. Actor and target positions are crop-relative. Set Actor to null when uncertain. Unsafe or unlocated frames add camera coverage only. Feed the resulting children back through Map. Use Rank to inspect candidates. Pick occasionally favors gaps, walls and visible frontiers.

AutoMapper tracks contiguous frames. A fork without a live parent stream, registration break or segment limit starts a new local map. WorldCoverage counts arrivals within each map. Overlapping maps can count the same ground twice. Visual matches influence retries and ranking across maps. Only direct attempts exclude a specific action at its source. Verify crossings and inventory gains separately.

Serialize Save() with System.Text.Json and pass the deserialized SurveyArchive to CheckpointExplorer.Restore(adapter, archive). The scope and crop must match. Live pixel streams restart on restore. For incremental journals, keep a separate directory per scope and geometry, import Patterns, replay samples with Add in insertion order, then replay delivered tickets with Record. Do not mix journals from different games.

See [the tests](../CopperPlay.Tests/CheckpointExplorerTests.cs) for a minimal adapter and archive round trip.

## Optional world graph, interaction trials and HUD history

Implement `IInteractionAdapter` to supply legal actions and relative weights for a patch at a specific checkpoint. A host knows its controls and the geometry of its interface. CopperPlay owns landmark matching, observation history, candidate selection and evidence handling.

```csharp
var survey = new CheckpointExplorer(adapter);
var learner = new InteractionExplorer(survey);
foreach (var frame in frames)
{
    var sample = survey.Map(frame.Scene);
    var prior = survey.Nodes.GetValueOrDefault(sample.Parent);
    var pixels = prior == null ? null : readCrop(prior.Id);
    learner.Observe(SurveyObservation.Capture(learner.World, sample, frame.Scene.Pixels,
        adapter.Width, frame.Hud, prior, pixels));
}
var choice = learner.Select();
if (choice != null)
{
    var ticket = learner.TicketFor(choice, episode, latest);
    if (TryQueue(ticket.Id, ticket.Aim)) survey.Record(ticket);
}
```

* **WorldGraph** indexes distinctive corners and votes for a camera translation against fixed reference views. Conflicting or weak matches start independent places. Two distinct matching views must agree before one local map can share arrival evidence with another. A conflicting observation withdraws the overlap. Add the reported offset to coordinates in From to project into To. Edges point from the actual parent to its child. A missing reverse edge only means that a return has yet to be observed. Visual matches never authorize splicing replays.
* **ObservableState** accepts `HudReading.Slot` for named regions, `Meter` with a fill predicate, or `Tiles` for an unlabelled panel. A change must survive a second frame along the same parent chain. Only slots affect the inventory context. The same item can have several appearances, and a slot change can be an equipment swap. A hidden inventory cannot be inferred reliably from a single frame.
* **InteractionExplorer** alternates between movement and interaction candidates when both exist. Registered overlapping crops supply stationary hypotheses through ObjectDiscovery. Movement discounts arrivals in the same visible inventory context. Interaction attempts are specific to place, position, shape, action and context. An already visited cell can still contain an untested interaction.

For controlled experiments, call `Select` before delivery. If `TargetAt` returns a patch, initialize an `ObjectStudy` with the same scope, checkpoint ID, crop and an independently captured aligned second observation. Call `Probe` with the proposed action, its input plans, a bounded budget and the host's checkpoint simulator. ObjectStudy repeats the active and omitted-input runs twice each. A null result means no eligible trial ran. Use the resulting effect to decide whether to enqueue, defer or filter the proposal. A linked result supports an association. Independently validate the goal and the route before accepting it.

### World topology, saturation and strategic advice

After observing checkpoints, call `learner.Topology()` for an offline snapshot
or `learner.Strategy(limit: 8, eligible: Allowed)` for a map and a shortlist.
Use the same thread for observation and selection. Rebuild snapshots when new
evidence arrives. Restoring both journals also restores the inputs to this analysis.

Each safe actor position belongs to a grid cell in its local map and displayed
inventory context. Cell IDs are representative checkpoint IDs. `map.At(id)`
looks up a checkpoint. `map.Component(cell.Id)` gives weak connectivity.
`map.Route(a.Id, b.Id)` searches only observed directions. An empty route means
the same cell and null means no known route. Each link retains an example
checkpoint pair and its input. Different witnesses may come from different
branches. Replay from the actual source before trusting a multi-link route.
Disconnected components can reflect incomplete coverage or registration cuts.

`Activity(cell.Id)` counts outgoing attempts in checkpoint ID order. Discovery
means a previously unseen directed link. Repeats, stationary results and unsafe
outcomes increase the stagnant count. Four consecutive attempts without a new
link lower priority. A new link resets the streak. A missing actor in an
otherwise safe sample gives no evidence. `Pattern` also tracks unambiguous
adapter-confirmed attempts by visual exit key and inventory. Saturated options
remain available after fresh ones. Scores and map statistics never award goals.

The host can implement `ISurveyAdvisor` with a local policy or a remote model.
For example, given an existing interaction explorer and its underlying survey,

```csharp
var menu = learner.Strategy(limit: 8, eligible: Allowed);
var choice = await menu.ConsultAsync(advisor, Allowed, cancellationToken);
if (choice != null)
{
    // Apply host safety rules and run required paired probes before delivery.
    var ticket = learner.TicketFor(choice, episode, latest);
    if (TryDeliverVerified(ticket)) survey.Record(ticket);
}
```

For asynchronous workers, serialize `menu.Brief` and retain the original
`menu`. Return a `SurveyDecision` with the same scope and revision and a ranked
array of distinct one-based option numbers. Call `menu.Resolve(decision, Allowed)`
on the owning thread before delivery. An invalid reply or abstention yields
null. The resolver rechecks current exclusions, availability and new saturation.
Expire old menus in the host. For a local fallback, call `menu.Recommend(Allowed)`
to favor fresh, unvisited options and diversify the last twelve orders by kind
and move. A brief contains counts across the survey and a
bounded selection of local links. Coordinates use the adapter's crop. Treat
inventory IDs as anonymous within the snapshot. No provider, prompt, credentials
or spending policy are built into the library.

### Inventory checks and passage memory

Implement `IPickupAdapter.Pickup(move)` for collection inputs. Return a
`PickupSlot` with the channel name and the empty appearance measured by
`HudReading.Slot`. Return null for other inputs. Set `CheckpointMove.Target`
to the move name and supply exactly one `name/appearance` fact per displayed
slot at the origin and both tails of every simulation. Keep meters separate.

Call `Assess(choice)` after `Probe`. Only forward a pickup route for
`InventoryOnly` or `LinkedPickup`. Both require repeated action and omission
runs, stable readings, an unchanged control and exactly one empty-to-occupied
slot change. Only the latter links the change to a unique altered patch.
The host still needs independent evidence to identify a specific quest item.
Older trials without slot evidence cannot teach pickup shapes.

Before a probe, the explorer skips unique shapes moving relative to the
registered background and lowers the priority of duplicated patterns.
These are local heuristics. A moving collectible can be missed and a
stationary enemy can still be tested.

Movement groups attempts by registered place, half-grid target cell, kind,
move and visible inventory. A safe matching input ending near a previously
distant target in the same registered view and inventory closes that approach.
Failed approaches share a cooldown. Restore rebuilds these decisions from
the recorded samples, observations and orders.

Persist both `survey.Save()` and `learner.Save()` in the same snapshot. Restore the survey first, then call `InteractionExplorer.Restore` with it and the matching learning archive. Keep observations in insertion order. Use a distinct scope when changing crops, HUD definitions, controls or game builds. The host owns storage and simulator access.

See [survey learning tests](../CopperPlay.Tests/SurveyLearningTests.cs) for executable examples.

## Learning dependencies

`CopperPlay.Survey.DependencyGraph` connects observed acquisitions to the places and actions where capabilities may matter. Use one graph per game, observation scheme and control configuration. Store it alongside the matching survey. It has no emulator, filesystem or model dependencies.

1. Construct a `DependencyOption` with an exact checkpoint ID, stable site identifier, mechanism family, action and relevant visible facts. The site should include enough position information to distinguish two mechanisms in one view. Give alternative interactions distinct action names.
2. Use `Observe` to record a witnessed change on a parent-child route, such as a persistent new slot appearance from `ObservableState.Changes`. Supply the facts after the change, the destination checkpoint and a unique evidence reference. Exclude timers and incidental animation. An observed acquisition can be a previously owned item.
3. Use `Rank` to score available options. Higher scores favor previously unsuccessful sites with new capabilities and untested sites similar to successful ones. An action that consumed a capability elsewhere gets a penalty when it has no predicted benefit. The host can add travel and safety costs before selecting the highest score.
4. For a selected option, call `Probe` with its exact origin picture, input segments and the index of the activation segment. Each callback must restore the same checkpoint and return one digest per segment plus two independently measured endpoint readings. Preserve all relevant pre-existing facts in those readings. Supply a fact for a measured effect such as a barrier opening. Set Reliable to false if the effect cannot be judged. The host should verify that the action reached its target before counting a miss.
5. Use `Producers(fact)` to find evidence by location. `Explain(fact)` follows possible suppliers backwards with cycle and depth limits. Verify reachability from the current save before composing a route. Persist with `Save()` and `DependencyGraph.Restore(scope, archive)`.

```csharp
var graph = new DependencyGraph(scope);
graph.Observe(new(10, "shelf", "cache", "take", []), 11, ["item-A"], "slot-change-11");
var use = new DependencyOption(27, "north-entry", "gate", "activate", ["item-A"]);
var trial = graph.Probe(use, originPicture, "trial-27", plan, activationIndex,
    controls, fieldBudget, simulate);
var leads = graph.Explain("north-entry-open").ToArray();
```

The field budget covers two active runs and two equal-duration controls. Insufficient budget returns null. Divergent replay or a changed shared prefix rejects the trial. Unstable observations and drifting controls are inconclusive. An effect supports the tested action in its particular context. A consumed item alone creates no new progression fact. Contrasted prerequisites have a successful context and a no-effect comparison missing just that fact. Other hidden differences are still possible. Missing evidence never proves that an item is mandatory, a passage is impossible, or the game is complete.

See [dependency graph tests](../CopperPlay.Tests/DependencyGraphTests.cs) for a simulator callback, alternatives, scoped restore and blocked-site retries.

## Learning activation sequences and verifying entrances

Use `InteractionSequenceSearch` to test alternative timings, positions, equipment and controls at a site. Each `DependencyOption` supplies the exact source checkpoint, site, family, action and observed facts. Use separate checkpoints or explicit approach inputs for different orientations and inventory states. Keep the same scope only while the control names, observations and game build stay compatible.

```csharp
var search = new InteractionSequenceSearch(scope, controls);
InputSegment Hold(string key, int duration) => new([key], duration, 0, 0);
InputSegment Wait(int duration) => new([], duration, 0, 0);
var menu = InteractionSequenceSearch.Expand(option,
    [[], [Hold("left", 3), Wait(4)], [Hold("right", 3), Wait(4)]],
    [Hold("use", 5), Hold("use", 15), new(["use", "up"], 8, 0, 0)],
    [[Hold("up", 12), Wait(24), Wait(12)], [Wait(30), Wait(12)]],
    Hold("right", 10));
var next = search.Next(menu, remainingFields, candidateLimit: 80);
if (next != null && search.Probe(next, originPicture, remainingFields, simulate) is {} trial)
{
    remainingFields -= trial.Result.Fields;
    if (trial.Result.Response.State == MechanismState.Verified)
        QueueForReplay(trial.Sequence.Option.Source, trial.Sequence.Route(trial.Result.Access));
}
```

* The menu combines each approach with one activation segment, a follow-through and a final movement test. Set all controls explicitly per segment. Include at least two observations of the expected destination before the movement test. Use at most eight segments total. `Next` considers only the requested prefix of the menu. Rotate larger menus in the host. A null result means no eligible plan in that prefix and budget.
* The simulator restores the exact source and returns a `PassageFrame[]` with the initial frame and one observation per segment. Use the same coordinates within each zone. Set `Aligned` only when the player is in position immediately before activation. Set `Safe` false for an unsafe trajectory. Use a null actor or zone when uncertain. A zone identifies a particular side of a boundary or a recognized destination. A camera registration failure alone cannot identify a room.
* `MechanismStateTracker` compares reliable paired observations. Supply stable, target-local signatures for any available visual, audio, inventory, interface and movement channels. Use null for missing signals. Supply explicit enabled or rejected evidence only when independently recognizable. A sound or inventory change alone can yield a response. Two consecutive differential enabled readings support activation. An observed reversal can reveal a temporary effect.
* `PassageVerification.Test` runs each plan twice with activation and twice with just that segment replaced by an equal wait. A stable destination requires two more replays omitting the final movement. The actor must move relative to both the arrival and the idle control. Reserve six runs up front, debit actual fields and account separately for any interrupted work. If the omitted-activation route crosses, the returned route uses the wait. Neither route includes the diagnostic movement.
* Save the search with `Save()` and resume with `InteractionSequenceSearch.Restore(scope, controls, archive)`. Results guide future timing choices and retries. Only an independently reproduced route should update the host's world graph or supply a witnessed arrival to `DependencyGraph.Observe`. An observed arrival does not establish that the equipped item is required.

See the [interaction sequence tests](../CopperPlay.Tests/InteractionSequenceTests.cs) for replay comparisons, lost actors, temporary effects and archive restoration.

## Guarded interactions

Use `ThreatResponseSearch` before testing an exposed mechanism. The adapter supplies the exact source checkpoint, the site, threat family, visible facts, legal actions and a way to observe the player and threat. Reuse the same scope only while the controls and observations remain compatible.

```csharp
var defenses = new ThreatResponseSearch(scope, controls);
var option = new DependencyOption(source, site, family, "dodge", facts);
var dodge = new DefensePlan(option, DefenseKind.Evade,
    [Hold("left", 5), Hold("jump", 12), Wait(30), Wait(20)], First: 1, Count: 1, Window: 2);
var counter = new DefensePlan(option with { Action = "counter" }, DefenseKind.Counter,
    [Hold("left", 5), Hold("fire", 8), Wait(34), Wait(20)], First: 1, Count: 1, Window: 2, Cost: 1);
var plan = defenses.Next([dodge, counter], remainingFields, maxCost: 1);
if (plan != null && defenses.Probe(plan, originPicture, remainingFields, simulateDefense, maxCost: 1) is {} result)
{
    remainingFields -= result.Fields;
    if (result.Protected) QueueApproach(result.Plan.Option.Source, result.Plan.Inputs, result.Endpoint);
}
```

* Each trial restores the same checkpoint four times. Two runs use the proposed inputs. The other two replace only the defense segments starting at `First` with equal waits. Leave the approach, recovery and observation timings unchanged. Supply an initial `ThreatFrame` and one per segment. Include any damage during a segment in its reading, even if the player subsequently heals. Use the same coordinate system to assess readiness across camera motion.
* `Window` is the index of the first segment whose endpoint must be safe and ready to interact. Include at least two such endpoints. Set `Ready` only with evidence of a stable, usable position. Lost tracking, a fall or an occluded entrance cannot establish readiness.
* Track the same threat in both branches. Use `Unknown` when visibility is uncertain and `Clear` when the watched area is visibly empty. Reserve `Disabled` for direct evidence such as a disabling animation followed by sustained absence. Neutralization requires a counter, a disabled target throughout the observation window and a visible target in the comparison. Avoidance requires measured damage in the comparison. Neither result establishes a permanent change or a door opening.
* `Cost` is the adapter's declared resource expense. The default allowance is zero. Compare a stable `Resources` signature covering everything to preserve, excluding only explicitly allowed expenditure. `Next` favors cheaper options and learns timing preferences from similar encounters. Cap the menu and field budget in the host. Save and restore with `Save()` and `ThreatResponseSearch.Restore(scope, controls, archive)`.
* Replay the exact successful plan from its source and compare the endpoint digest before rotating the resulting checkpoint into `InteractionSequenceSearch`. Recheck player safety during the mechanism test. Persist the defense and passage evidence separately.

See the [threat response tests](../CopperPlay.Tests/ThreatResponseTests.cs) for matched controls, inventory loss, damage, ambiguous disappearance, and bounded replay.

## Recovering a long campaign

The host owns storage, process control and billing. The following APIs work independently and have no emulator or service dependencies.

### Request failures

Call `RecoveryPolicy.Decide` with a `RecoveryIncident` for one failed operation. Set `ChargeState.Settled` only after recording the receipt and `NotCharged` only with evidence that the attempt cost nothing. Leave uncertain usage at `Unknown`. Include outstanding reservations and previous holds when checking whether the next full attempt fits.

* `RetryConcise` requests a smaller answer after an unusable or truncated response. Keep the same task and output schema.
* `Retry` covers temporary connection, rate limit and service errors. The default allows two retries with delays of five and ten seconds. A longer server delay takes precedence. A delay beyond the configured maximum requires review.
* `Stop` respects explicit stops and insufficient allowance. `Review` blocks automatic recovery for uncertain charges, quota or authentication errors, exhausted retries and unclassified faults.

Persist the operation identity, retry count and due time before waiting. Recheck cancellation, account state and available funds before **each** dispatch. Save review decisions where supervisors can see them. Never clear a pending reservation on restart.

### Worker supervision

Create one `CampaignWatchdog` per worker with a stable campaign and role scope. Restore its `WatchdogArchive` across supervisor restarts. Poll `Observe(now, observation)` with a timestamp from the current process only. Check both process identity (including its creation time) and an exclusive lease. A live process or held lease blocks a restart even when progress is stale. Use `Stalled` to report a worker for inspection.

On `Restart`, obtain fresh observations and call `TryReserve`. Persist `Save()` atomically before launching. Recheck external controls, acquire the lease inside the worker and keep a single supervisor. Count every launch against the rolling limit. Set `DependencyReady` to false for a companion that needs another worker to be up first. Persist changes to the archive after observations as well.

### Checkpoint metadata

Group the authoritative manifest into stable pages, for example by checkpoint ID divided by 1,000. Include campaign, schema and page identity in the scope. Choose a version that changes on every write. Each page supports at most 65,536 entries and 64 MiB of metadata.

```csharp
var page = CheckpointIndex.Refresh(scope, manifest, cachedBytes, ReadAndVerify);
foreach (var entry in page.Entries)
    Register(entry.Stamp.Id, entry.Metadata);
if (page.Changed)
    ReplaceAtomically(CheckpointIndex.Encode(scope, page.Entries));
```

`ReadAndVerify` reads one source file and checks that its version and length still match. Only enable parallel loading if this callback is thread-safe. Removed IDs disappear on refresh. A corrupt or mismatched cache causes a rebuild from source. Validate the checkpoint ancestry and restore the selected snapshot against its recorded digest before resuming. Keep the ledger, full snapshots and replay evidence separate from the disposable index.

See the [campaign recovery tests](../CopperPlay.Tests/CampaignRecoveryTests.cs) for restart limits, stop conditions, cold builds and incremental reloads.
