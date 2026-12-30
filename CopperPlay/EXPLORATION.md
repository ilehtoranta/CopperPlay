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
