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

Persist both `survey.Save()` and `learner.Save()` in the same snapshot. Restore the survey first, then call `InteractionExplorer.Restore` with it and the matching learning archive. Keep observations in insertion order. Use a distinct scope when changing crops, HUD definitions, controls or game builds. The host owns storage and simulator access.

See [survey learning tests](../CopperPlay.Tests/SurveyLearningTests.cs) for executable examples.
