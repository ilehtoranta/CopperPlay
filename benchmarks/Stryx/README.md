# Stryx checkpoint benchmark

This optional .NET 10 host exercises the local CopperPlay project against
CopperScreen's lightweight A500 emulator. It uses private campaign snapshots
and known positive icon examples. It makes no model requests, starts no learner
and does not write to the campaign. The game, ROM, host, snapshots and replay
files stay outside the repository. The benchmark is separate from the portable
solution so normal builds and tests require none of those inputs.

## Reproduce

Use the Stryx campaign with nodes 0, 50, 3290, 3291, 3292, 4437 and 8893,
including the JSON ancestry of 4437 back to 0. Supply the original Kickstart
1.3 ROM and the matching QTX disk 2 zip containing one ADF. The host directory
must contain the matching CopperScreen Release assemblies and Presets. Its
benchmark friend assembly name is used to access checkpoint restoration.

From the repository root in PowerShell, with a new output directory each run:

```powershell
$campaign = 'D:\Codex\Stryx-Luna-1228\campaign'
$out = 'D:\Codex\Stryx-checkpoint-results'
$artifacts = 'D:\Codex\Stryx-checkpoint-build'
$env:TEMP = $env:TMP = $artifacts
New-Item -ItemType Directory -Force $artifacts | Out-Null
$disk = (Get-ChildItem 'D:\Data\Images\Games\OCS' -Filter 'Stryx*Disk 2*QTX*.zip').FullName
dotnet build benchmarks/Stryx/Stryx.csproj -c Release --artifacts-path $artifacts -p:CopperScreenBin="$campaign\engine" -p:NuGetAudit=false
dotnet "$artifacts\bin\Stryx\release\CopperScreen.Benchmarks.dll" $campaign 'D:\Data\ROM\Kickstart_13.rom' $disk $out --video
```

Omit `--video` to skip media export. The process returns zero only when all
four cases recover from an initial miss, survive search archive restoration
and match a continuous replay. The output contains search archives, final
screenshots, an intermediate checkpoint and the city-to-dome input recording.

## Observed results

Each timing sweep starts with a single rightward hold and an F1 press of six
PAL fields. The host waits 25 fields, checks the icon, waits another 10 and
checks again. A candidate must pass both checks and repeat all segment
picture digests from the same checkpoint. The reported counts include these
independent replay trials and exclude final continuous route verification.

| Objective | Start | Initial right hold | First successful hold | Attempts | Simulations | Simulated fields |
|---|---:|---:|---:|---:|---:|---:|
| Pistol | 0 | 25 | 19 | 4 | 5 | 318 |
| Red-blue item | 3291 | 60 | 51 | 6 | 7 | 689 |
| Stow pistol, then collect red-blue item | 3290 | 60 | 51 | 7 | 9 | 1,091 |
| Dome while retaining pistol | 4437 | 12 | 26 | 13 | 14 | 782 |

The two-stage case supplies a separate stow-and-approach move. The planner
gates the pickup on the stowed pistol icon and restores the verified
intermediate snapshot for each timing. The dome case starts with the movement
duration of a recorded miss, uses a two-field stride, and verifies the entire
611-field route from the city after search. The other cases use a three-field
stride and deliberately mistimed starting moves. These are first hits in the
specified search order, with no claim of optimality.

This measures local timing repair with supplied candidate controls and a
game-specific HUD recognizer. It does not measure autonomous object recognition,
Lifeforce key discovery or whole-game completion. Timing alone can fail when
the approach is wrong. In exploratory runs, varying the same rightward hold
from later snapshots 4441 and 4445 failed to recover the dome. Rewinding to
4437 preserved the stowed pistol and made the interaction reachable.

## City mapping benchmark

Use the same build with `--map` in place of `--video` and a fresh output
directory. This runs the mapping benchmark on its own. It needs the node 0
snapshot and the JSON ancestry of nodes 13432, 13947 and 3292. The benchmark
replays each branch from the origin and checks every recorded action picture.
It crops away the HUD and border and samples the original framebuffer every
12 fields and at each checkpoint. CopperPlay registers the camera offsets
without using player locations or expected route endpoints.

| Branch endpoint | Camera X | Camera Y |
|---|---:|---:|
| 13432 | 166 | 96 |
| 13947 | 2,784 | 152 |
| 3292 | 320 | 176 |

These are regression baselines in native raster pixels relative to the
starting view. They are measured from the recorded routes. The check also
requires all 79 distinct checkpoints, 631 cells in view and six distinct
arrival cells after combining the branches. Cells span 36 × 36 native
pixels. Seven hand-labeled player positions include two observations in
one cell. The remaining checkpoints contribute only camera observations.
The map cannot establish which neighboring cells are reachable.

* `map.svg` shows the registered views, approximate player positions in
  green and adjacent cells without confirmed arrivals in dashed yellow.
  Point at a cell for counts. Moving sprites can repeat across the mosaic.
* `map.json` contains the resumable map archive without images. The run
  verifies that the same cells and frontiers survive a JSON round trip.
* `coverage.json` contains the grid and 24 directed edges from arrival
  cells toward neighbors with no recorded arrival.

Keep the output private because the SVG embeds game imagery. This measures
mapping of existing routes. No key search or automatic player recognition
is involved.

## Object interaction benchmark

Use the same build with `--objects` and a new output directory. Supply
snapshots 3291, 3292, 4437, 8893 and 14412. Each pickup study starts at
a fresh local root. The host supplies the player position, a same-floor
search band, the active inventory slot, rightward approach timings and
two possible buttons. The detector compares the initial scene with a
second crop eight fields later, then tests the nearest candidate ahead.
It receives no target coordinates or expected icon during the search.

| Start | First linked move | Paired experiments | Simulated fields |
|---|---|---:|---:|
| 3291 | Right 51, F1 6, release 35 | 12 | 4,776 |
| 4437 | Right 32, F1 6, release 35 | 2 | 584 |

Each pair includes two independent runs with the selected button and
two with that interval replaced by release. The final 10 fields form
the observation tail. The table excludes the second discovery crop and
the subsequent checkpoint planner verification. The planner retries
each learned move from the original root after a JSON round trip.
Only after that does the benchmark compare the new inventory fingerprint
against the separately recorded red-blue item and dome examples.

The private outputs are `objects-3291.json`, `objects-4437.json` and
`upper.json`. The last file lists candidates at checkpoint 14412. The
small blue square ranked fourth of 32 in the sample. Its known screen
position is used only to evaluate detection. No interaction with that
square or Lifeforce key discovery is established by this benchmark.
