# Paired exploration benchmark

This optional .NET 10 host tests automatic strategy selection on private
A500 recordings and original media. It creates two machine copies per
origin, releases inputs on one and applies an input on the other. It
samples both at 8 and 32 PAL fields. Each horizon has a separate selector.
Game-specific setup, cropping, inputs and expected results stay in the
benchmark. The selector receives a scope, an origin ID, the duration and
three rasters. The run makes no model requests and writes no campaign data.

## Reproduce

Use the matching CopperScreen Release binaries and Presets. Supply the
Lotus 2 Forest Course SET checkpoint, the Operation Thunderbolt FR disk-one
IPF zip, and the Stryx city campaign with snapshots 13926 through 13947.
The benchmark runs against the local CopperPlay project.

```powershell
$campaign = 'D:\Codex\Stryx-Luna-1228\campaign'
$env:TEMP = $env:TMP = 'D:\Codex\exploration-build'
New-Item -ItemType Directory -Force $env:TEMP | Out-Null
$rom = 'D:\Data\ROM\Kickstart_13.rom'
$games = 'D:\Data\Images\Games\OCS'
dotnet build benchmarks/Exploration/Exploration.csproj -c Release --artifacts-path $env:TEMP -p:CopperScreenBin="$campaign\engine" -p:NuGetAudit=false
$exe = "$env:TEMP\bin\Exploration\release\CopperScreen.Benchmarks.dll"
dotnet $exe race $rom (Get-ChildItem $games -Filter 'Lotus Turbo*Gremlin*.zip').FullName 'D:\Codex\Lotus2-Luna\start.game-longplay'
dotnet $exe rail $rom (Get-ChildItem $games -Filter 'Operation Thunderbolt*Disk 1*').FullName -
dotnet $exe city $rom (Get-ChildItem $games -Filter 'Stryx*Disk 2*QTX*.zip').FullName $campaign
```

## Observations

Each line prints the origin, interval, individual vote and selected policy.
The process checks the selected modes and a JSON archive round trip.

| Fixture | Paired origins | 8 fields | 32 fields |
|---|---:|---|---|
| Lotus Turbo Challenge 2 | 6 | Fallback throughout | Course from field 500 onward |
| Operation Thunderbolt | 3 | Encounter at field 8400 | Encounter at field 8400 |
| Stryx | 22 | Intermittent spatial evidence | Spatial at 13929–13944, then fallback |

Lotus accelerates from SET. At fields 300 through 800, the input branch
alternates steering directions with acceleration between probes. Short
samples mostly change the car sprite in a fixed region. Longer samples
capture the steering effect on the road.

Thunderbolt follows CopperScreen's bounded disk-one gameplay sequence,
pressing fire and the left mouse button for 20 fields at 6000 and 8000.
The probes move the mouse and fire from fields 7800, 8100 and 8400. The
road moves independently on the release branch.

Stryx tries rightward movement from consecutive recorded checkpoints.
Camera coasting affects both branches. The policy returns to fallback
when the input stops providing sustained evidence of extra movement.

These are regression cases used during development. They measure strategy
selection on specific scenes. They do not measure race performance, shooting
accuracy, discovery of items or completion. State exploration is covered by
synthetic fact changes in the portable test suite.
