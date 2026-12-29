# Passage discovery

`CopperPlay.PassageDiscovery` tests whether a player can move through a surface that appears solid. It is an optional search tool for fixed-scale, scrolling scenes. A host must be able to restore an exact checkpoint privately. The screen capture viewer can display the resulting atlas and pins. It cannot run emulator branches by itself.

## Host integration

Create one study per game scope, continuous area and crop. Use the same input vocabulary as the checkpoint planner. An origin must identify an exact restorable state, including inventory, timing and any switches. A screen hash alone is insufficient.

```csharp
var study = new PassageDiscovery(scope, mapName, width, height, controls);

// For each registered checkpoint, retain the returned hypotheses.
// Camera and site positions are world pixels. Focus is viewport-local.
// Motion is the difference between current and prior camera positions.
sites.AddRange(study.Scan(policy.Mode, origin, camera, pixels, focus, motion));

// Optional if the host maintains compatible exploration evidence.
sites.AddRange(study.MapClues(policy.Mode, origin, camera, focus, pixels, world, objects));

// The host specifies the game's legal control names and timings in fields.
IEnumerable<InputSegment[]> Moves(PassageSite s) =>
    PassageDiscovery.PlatformMoves(s, "left", "right", "up", 112, 16, 72, "down", "fire");

var trial = study.Step(policy, cumulativeSearchFields, sites, Moves, Simulate);
```

* `Scan` looks for narrow gaps between textured surfaces when descending, and tall walls against open space. `MapClues` adds visible unvisited cells next to verified arrivals and repeated or linked object patches still present in the current scene. A host can supply other hypotheses and action menus.
* `AdaptiveExploration` must select spatial mode. The default `Step` allocation starts at 5% of the cumulative field budget. It rises to 15% after a discovery and falls after batches of three misses. No probes run in course, encounter, state or fallback mode. For a dedicated experiment use `Rank` and `Test` with an explicit cumulative probe limit.
* `Simulate(string origin, InputSegment[] inputs)` restores the given state on every call. Return a `PassageTrace` with the origin, safety assessment and independent row-major RGB frames including the initial and final fields. Provide a viewport-local actor position for each action sample. Use `AutoMapper.Masked` for overlays. Provide enough intermediate samples to register scrolling and distinguish brief sprite motion from persistent scenery changes.
* Each probe reserves four simulations. The action and equal-duration neutral control must each replay identically. A mismatch throws without recording a failed move. The detector compares aligned scenery around the actor across successive samples, excluding the sprite center. An opening requires travel through a broad changed region that remains textured in the neutral branch. The reported point is a position on that crossing.
* `NoOpening` describes this input at this checkpoint. `Inconclusive` covers unsafe or untrackable branches and absent actor estimates. Neither proves permanent blockage. Rejected probes stay in memory. An inventory change creates a new origin. Matching patterns prioritize previously successful inputs only when the current menu permits them.
* Pass `study.Suggestions(origin, tail)` into the spatial menu of `CheckpointPlanner.StepAdaptive` alongside ordinary proposals. The planner independently evaluates the added neutral tail, safety and goal progress. No trial changes the live game. Persist with `Save()` and `PassageDiscovery.Restore(scope, mapName, controls, archive)`. Restore the host checkpoints separately.

The detector can miss invisible, unchanging collision boundaries, doors with tiny visual changes, teleports and transitions with insufficient overlap. Large foreground animations or an inaccurate actor position can cause false positives. A game with no secret rooms can still yield hypotheses.

## Superfrog 1–1

Run on Windows with .NET 10, a private CopperScreen build with Presets, Kickstart 1.3, the user's Superfrog IPF archive and the [Dream17 reference](https://dream17.abime.net/xtra_superfrog_map1-1.png). Use a new output directory. Keep media, captures and results outside source control.

```powershell
$work = New-Item -ItemType Directory -Path (Join-Path D:\Codex ([guid]::NewGuid().ToString()))
$env:TEMP = $env:TMP = $work.FullName
$engine = 'D:\path\to\CopperScreen'
$rom = 'D:\Data\ROM\Kickstart_13.rom'
$zip = 'D:\Data\Images\Games\OCS\Team17\Superfrog_35.zip'
$reference = 'D:\path\to\xtra_superfrog_map1-1.png'
dotnet build benchmarks/PassageDiscovery/Discovery.csproj -c Release --artifacts-path "$work\build" -p:CopperScreenBin="$engine"
dotnet "$work\build\bin\Discovery\release\CopperScreen.Benchmarks.dll" $rom $zip $reference "$work\output"
```

The navigation controller repeats 44 fields of right and 36 fields of up-right. After sustained tracking loss it rolls back from its furthest saved camera position and changes the jump timing. It samples every four PAL fields, saves checkpoints every eight and tests steering against idle to select the exploration mode. The estimated player position is the center of the playfield. A blank-frame check rejects obvious cuts. It does not read a lives counter.

The study ranks hypotheses from the retained frames. The benchmark gives it a dedicated 3,200-field allowance for probes and replays, separate from navigation, calibration and startup. Control timings and visual thresholds were developed on this level. The search has no entrance coordinates, conventional solution replay, reference image or required discovery count. It writes its trials before the evaluator opens the reference. The scorer compares registered positions with the independent Dream17 matcher and checks the two known entrance regions. It fails on extra or missing detections, any position mismatch or fewer than 300 matches.

The controller already runs through the cliff on its ordinary route. The experiment verifies the opening against a neutral branch. The lower shaft requires the alternate route. This tests discovery of entrances on one development level. It does not measure full-level exploration or generalization to other levels.

| Measurement | Recorded run |
| --- | ---: |
| Retained navigation samples | 321 |
| Unplaced navigation samples | 4 |
| Rollbacks | 1 |
| Visual clues | 10 |
| Probes | 5 |
| Simulated probe fields | 3,104 |
| Reproducible openings | 2 |
| No opening / inconclusive | 2 / 1 |
| Exact positions / mismatches / ambiguous | 368 / 0 / 25 |

Open `report.html` offline to compare the control and action at each sampled field. `found.cmap` opens in AutoMapper. The SVG includes the opening pins. The PNG is the observed mosaic. The trial archive, retained navigation input log and coordinate report are in `trials.json`, `navigation.csv` and `positions.csv`.
