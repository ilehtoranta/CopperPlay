# Recovering from repetitive exploration

Use the survey APIs in `CopperPlay.Survey` to decide when to change strategy and which local interactions merit a replay. Keep the observations, attempts and templates scoped to one campaign and one coordinate system.

## Detect a plateau

Feed `ExplorationRecovery.Assess` the **delivered** attempts in chronological order. Group timing variants and directions under a strategy name when they pursue the same objective. Choose a progress signal appropriate to that objective, such as a verified arrival. A new screenshot or a recommendation alone does not demonstrate progress.

The default window contains 32 attempts. A successful attempt resets the count. After at least 16 unsuccessful attempts, a strategy accounting for at least 30% of them appears in `Overused`. A host can reserve some decisions for alternatives while keeping occasional opportunities to return to a familiar route.

```csharp
var plateau = ExplorationRecovery.Assess(delivered);
bool Alternative(Choice choice) =>
    Eligible(choice) && !plateau.Overused.Contains(choice.Exit.Goal.Kind);
var menu = explorer.Strategy(8, Alternative);
if (menu.Brief.Options.Length == 0)
    menu = explorer.Strategy(8, Eligible);
```

Use the same eligibility checks when resolving a prior menu. Keep the original survey and its evidence.

## Discover candidate sites

Build an `InteractionSitePattern` from a rectangular patch of stable pixels. Its origin is the expected interaction point relative to the patch's top left. For example, an origin below the patch can describe where to stand beneath a sign. `Find` searches a bounded rectangle of possible origins and returns the strongest matches. Agreement is the percentage of identical pixels at the same scale.

Confirm each match using an independent landmark, registered world coordinates or another view. Repeated scenery can look identical in different areas. Check the actor, safety and inventory in the exact source checkpoint. Treat a visual match as a hypothesis.

## Revisit with changed inventory

Give each `SiteOpportunity` a stable site identity, the source checkpoint, a canonical inventory signature, approach distance and a safety decision. Include the relevant slot names and values in a stable order. Keep unknown inventory out of the comparison. Record `SiteAttempt` only for completed experiments.

`ExplorationRecovery.Rank` shares a trial limit across all saves for the same site and inventory. The default is four. The nearest safe save represents each combination. Previously tested sites can return with new inventory. Untested sites and comparisons alternate priority, and verified sites retire. Missing candidates, failed restores and canceled trials must not consume the allowance.

Take proposals in order, construct legal plans for the exact checkpoint, then use `InteractionSequenceSearch.Next` and `Probe` with the host's field budget. Persist the paired evidence before updating the menu. A changed light or spent item does not verify a crossing. Check the destination and subsequent control before promoting a route.

See [tests](../CopperPlay.Tests/ExplorationRecoveryTests.cs) for examples.
