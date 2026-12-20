# CopperPlay

CopperPlay is a .NET 8 class library for deterministic planning in simulation hosts.
It has no package or project dependencies. The host owns the simulator, actions,
observations, scoring and any final commit. The DLL performs no file, network,
emulator or model operations.

## Build and reference

From the repository root, build and test independently with the repository SDK.

```sh
dotnet build CopperPlay/CopperPlay.csproj -c Release
dotnet test CopperPlay.Tests/CopperPlay.Tests.csproj -c Release
```

The test project uses .NET 10. The library targets .NET 8. In another .NET 8+
application, use a project reference to CopperPlay.csproj or place the Release
DLL beside the consuming project and add this item group.

```xml
<ItemGroup>
  <Reference Include="CopperPlay">
    <HintPath>CopperPlay.dll</HintPath>
  </Reference>
</ItemGroup>
```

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
