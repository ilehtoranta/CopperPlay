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
