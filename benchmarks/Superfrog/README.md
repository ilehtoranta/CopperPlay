# Superfrog 1–1 · Magic Woods

Optional Windows integration test for [AutoMapper](../../tools/AutoMapper/README.md). Run from the repository root with .NET 10, a private CopperScreen build with its Presets folder, Kickstart 1.3, the Superfrog IPF archive containing `SuperFrog_DiskOne.ipf`, and the [Dream17 reference PNG](https://dream17.abime.net/xtra_superfrog_map1-1.png). Keep media and results outside source control.

```powershell
$work = New-Item -ItemType Directory -Path (Join-Path D:\Codex ([guid]::NewGuid().ToString()))
$env:TEMP = $env:TMP = $work.FullName
$engine = 'D:\path\to\CopperScreen'
$rom = 'D:\Data\ROM\Kickstart_13.rom'
$zip = 'D:\Data\Images\Games\OCS\Team17\Superfrog_35.zip'
$reference = 'D:\path\to\xtra_superfrog_map1-1.png'
dotnet build benchmarks/Superfrog/Superfrog.csproj -c Release --artifacts-path "$work\build" -p:CopperScreenBin="$engine"
dotnet "$work\build\bin\Superfrog\release\CopperScreen.Benchmarks.dll" $rom $zip $reference "$work\output"
```

The benchmark takes one 332 × 244 viewport every four PAL fields and masks the coin counter. All three sessions stay in level 1–1. The first follows the game's demonstration. Two scripted joystick routes branch from a common gameplay state. Save and restore must preserve every rendered pixel after the demo and again after both routes.

* **Lower tunnel** drops off the right side of the first spring platform and jumps back left over the spikes. The concealed floor opens at about field 424. Running left through the tunnel leads to a spring that propels the frog back through the starting logs.
* **Cliff passage and exit** enters the cliff beyond the trees, takes the spring to the upper path and continues to the locked exit sign.

The mapper receives only the viewport. After each capture, an independent evaluator compares patterns of adjacent pixel edges against unique patches in the reference image. It requires at least ten votes and twice the runner-up's count. The first accepted correspondence sets one origin for all three sessions. Remaining matches test the exact camera coordinates relative to it. The published map also helped plan the routes.

Placement accuracy alone can pass while a passage is missing. The benchmark separately checks for observed pixels along both passage centerlines and their spring shafts, plus the hidden drop into the lower tunnel. Missing any of these spans fails the run. These checks measure visibility and cannot establish whether a wall is passable.

| Session | Samples | Exact positions including origin | Ambiguous | Disagreements |
| --- | ---: | ---: | ---: | ---: |
| Demonstration | 408 | 392 | 16 | 0 |
| Lower tunnel | 175 | 166 | 9 | 0 |
| Cliff passage and exit | 424 | 402 | 22 | 0 |

The measured run kept one area with no tracking losses and 2,692,216 observed pixels, 41.7% of the 4,800 × 1,344 reference rectangle. This measures visibility. It does not measure collectibles, reachable terrain, sprite removal or actor tracking accuracy. The process returns a failure code for any disagreement, tracking loss, extra area, failed passage check or fewer than 900 matching samples.

Open `survey.html` offline to switch sessions, scrub the captured viewports and inspect placement errors. Select **Show passage** on either joystick route to zoom to the corresponding tunnel. The output also includes `coordinates.csv`, `summary.txt`, a resumable `magic-woods.cmap` and PNG/SVG exports. Demo field numbers count from boot. Joystick fields count from the start of the route.

## Optional collection benchmark

Append `--collect` after the output directory. The regular benchmark continues to work without it. Use a fresh directory for each run.

```powershell
dotnet "$work\build\bin\Superfrog\release\CopperScreen.Benchmarks.dll" $rom $zip $reference "$work\collection" --collect
```

The host reads the two-digit HUD before masking it and supplies sprite detections from the PAL crop. This profile recognizes coins, apples, bananas and cherries. It does not cover every item family or power-up. Animation, moving drops, occlusion and sampling every fourth field can lead to missing, duplicate or inaccurate sites. The map and reference image never supply item coordinates to the detector.

First, a separate opening experiment chooses a direction from the nearest detected coin, tests six joystick timings from the same checkpoint and replays the winner. The host limits this experiment to the safe opening ledge. The benchmark requires four coins and an exact replay of all 36 frame images and the pickup total. `opening.json` contains that plan. It is separate from the three fixed mapping routes.

| Mapping route | HUD start → end | Counter decrease | Locations linked |
| --- | ---: | ---: | ---: |
| Demo | 90 → 75 | 15 | 7 |
| Lower tunnel | 90 → 78 | 12 | 2 |
| Cliff passage and exit | 90 → 50 | 40 | 13 |

Use the **Items** overlay and the frame slider in `survey.html`. The HUD follows the selected frame. Markers show the catalog at the end of that run. `items.csv` records area coordinates, type, evidence and cumulative sightings. The atlas retains discoveries across runs, resets pickup credit at every restart and saves only the last run's progress. The combined 181 sites are visual candidates. They cannot establish a level total.

Green markers indicate plausible locations linked to a counter change and persistent absence near the camera center. The counter can change by several units between samples. A group of overlapping sprites may be ambiguous. Unconfirmed locations stay available for review. The counter measures the exit requirement and cannot establish that every item in the level has been collected.
