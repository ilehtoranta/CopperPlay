# Cold search

## Development progress signals

On the development builds use a local package with CopperPlayColdSearch,
CopperPlayColdProgress and CopperPlayProgress enabled in the host. A matched
control must hold the counter steady before a gain can start a hypothesis.
The first gain buys more exploration. A second supported gain contributes
to progress. Exploration scores reflect advance frequency.

An isolated follow-up increase starts a forecast tied to the action's
position. Each child inherits the forecast independently. The counter must
remain continuous and reach the target on an actual endpoint with a stable
or higher follow-up. Shorter actions can extend the wait to at most three
edges when their omissions also predict the same target and stay within
the expected range. Missing readings, regression or a lost prediction
cancel the outstanding forecast.

`OutcomeReading.Credits` lists newly attributed amounts and source positions,
including first gains still awaiting repetition. When every omission of the
current action holds at the earlier target, the earlier action earns the
predicted amount and the current action can earn a separate stable excess.
If that excess is still growing, it starts its own forecast. Ambiguous
overshoot earns no extra credit. `Advances` names each advancing counter
once per observation, even if two actions earned separate credits.

ColdPlaces uses the semantic place probe's pooled colour descriptor and
clipped distance, comparing up to six views on the current ancestry. It
counts newly reached areas only after input-dependent camera displacement
survives follow-up. Place coverage affects exploration, never victory.
This conservative estimate misses traversal on a stationary camera and
can drift across cuts. It does not import a demonstrated route or inputs.

Promising edges extend the priority bonus for three to twelve decisions
depending on progress and territory. Explicit depth, field and transition
limits still apply. The best replay remains selected by objective evidence.

Use one `ColdSearch<T>` per fresh `EpisodeSearch<T>`. The host supplies a root
observation, a finite menu of available experiments and a simulator. No control
mapping or demonstrations from another session are required.

1. Call `Next(limits, survey)`. Survey receives a position index and returns the
   candidate actions at that exact position. Survey once per node. Account for
   survey work on the position. Return an empty menu only for an exhausted node.
2. Restore the requested parent in a private simulator. Use an exact snapshot or
   replay the parent prefix from a retained ancestor. Check that the entire trial
   fits the remaining simulator budget before executing it.
3. Execute the inputs, collecting a digest per input. Use matched omissions for
   causal effects. Call `episode.Observe(request, trial)` and pass the resulting
   index to `plan.Observe(index, optionalEvidence)`.
4. Repeat until the budget, goal candidate or available branches stop the search.
   Use `Route(plan.Best)` for the strongest observed prefix. An empty prefix means
   no improvement over the starting observation.
5. Call `Verify` with a fresh forward simulator and an independent endpoint check.
   Inspect both Exact and Completed. A replay mismatch invalidates completion.
   A rejected candidate requires review of its evidence before resuming.

Use an absolute, comparable progress measurement for the episode when available.
The default counts distinct input effects on the path. This measures discovery,
not distance to victory. Two quiet probes suggest a stall. Such a branch can
still be explored. Mark definite failures only with independent outcome evidence.
State keys should identify comparable observations. The planner retains distinct
prefixes even when their observations match.

`Archive()` groups observations by failure kind and state key, with the shortest
observed reproduction, earliest attempted rewind on its path and alternate child
indices. Alternatives are experimental comparisons, not proof of a cause.
Store the origin identity and input histories with the report. Observations,
screen digests, controls and saved states belong in the host's private storage.

For continuation retain the episode (including surveyed menus) and Evidence.
Construct a planner with the original first observation and call Record for the
remaining observations in insertion order. Do not mix roots or mutate previously
recorded positions. Simulator snapshots are host-owned and can be evicted if
the exact prefixes remain replayable.

## CopperScreen offline probe

Pack a unique development version into a local feed. Build
`tools/LongplayProbe/LongplayProbe.csproj` in a private copy with
`-p:CopperPlayBoundaryVersion=<development-version> -p:CopperPlayColdSearch=true`.
Use an isolated restore so development references stay out of public lockfiles.
The pinned 0.1.0 package predates this API.

Run the probe with `--offline-cold checkpoint new-report ROM disk attempts`.
The probe uses the existing A500 profile, replays the saved prefix and runs
1–511 trials subject to the episode limits. It uses no advisor. The report
includes the parent tree, action records, observations, example failures and
verification results. Keep the matching original checkpoint alongside it.
The experimental adapter now uses ColdOutcomes when at least two observations
are available. Feed it the endpoint, a later view and matched omissions. Pass
the resulting reading through Interpret before recording the position. Repeated
stable gains on a counter can indicate progress. A reversible gauge or a clock
can still be misleading. A unit loss with a visual reset is a suspected death
and stays explorable. Clear, persistent death or defeat text triggers rewind.
Victory requires a persistent result message and fresh confirmation on replay.
The English message vocabulary is generic. Unreadable scenes and unsupported
languages may return Unknown. A bare game-over message has ambiguous polarity.
Repeated milestones with identical wording earn credit once per path. Preserve
the observation windows or the outcome model for continuity across sessions.

ColdSearch selects the best eligible route by victory, distinct milestones,
confirmed return, progress frequency and finally shorter elapsed time. Each
counter needs at least two isolated gains on the same path. Its return sums
attributable increases above the previous high, excluding starting values and
passive drift. Each delayed credit is capped at its own forecast.
Each return is divided by the best eligible return for that counter before
summing across counters. New maxima can therefore change the ranking of
earlier routes. Exploration still uses the original frequency signal. Archived
observations without reward amounts retain their original progress ranking.

The desktop play loop is unaffected.
