# GrueBox audit for CopperPlay

**Recommendation** — Adopt the replay diagnostic first. Use the existing CopperScreen offline report to publish compact, evidence-linked lessons next. Defer continuous queueing until there is a measured delay worth covering. Keep CopperPlay’s public API and package dependencies unchanged for the first two steps.

## Scope and evidence

- [GrueBox at 5e80d83](https://github.com/QM-Code/GrueBox/tree/5e80d83cf612df02e910077bee5f11f08f79879c) contains an application specification, eight JSON schemas, nine JSON samples and a [static prototype](https://github.com/QM-Code/GrueBox/blob/5e80d83cf612df02e910077bee5f11f08f79879c/prototypes/index.html). Its [acceptance suite](https://github.com/QM-Code/GrueBox/blob/5e80d83cf612df02e910077bee5f11f08f79879c/guide/verification.md) describes checks for an implementer. There is no runnable player, trained policy, emulator integration or benchmark showing higher game completion rates.
- CopperPlay was audited at local commit `8d4d516`. Its [library contract](CopperPlay/README.md) assigns execution, persistence, decisions about completion and external services to the host. [Repository guidance](README.md) assigns native replay to CopperScreen. No CPU or chipset changes are indicated.
- I also inspected the local CopperScreen working tree based on `ed21f9c`, including existing uncommitted changes in `LongplayDirect.cs`. Its default package pin is 0.6.0. Tests below used the CopperPlay checkout, which may differ from the published package. CopperScreen paths refer to that separate checkout.

## 1. Check what actually ran

**High value, small initial change.** The [calibration strip](https://github.com/QM-Code/GrueBox/blob/5e80d83cf612df02e910077bee5f11f08f79879c/examples/README.md) moves one column per tick, starting at zero. I exercised both JSON recipes with a small independent queue simulation. Appending at tick 5 gave 20 ticks. Without the append the queue emptied at tick 15. Pausing at 5 and changing the source after the append preserved the queued inputs in that simulation.

The stronger regression case changes two inputs while preserving every checkpoint listed in the guide. Each column below is the position *after* that tick.

| Applied controls in order | 5 | 12 | **13** | 14 | 15 | 20 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 12 right, 3 neutral, 5 left | 5 | 12 | **12** | 12 | 12 | 7 |
| 12 right, 1 right, 1 left, 1 neutral, 5 left | 5 | 12 | **13** | 12 | 12 | 7 |

I used the original three holds as the requested plan, with one synthetic picture ID (tick and column) per hold at ticks 12, 15 and 20. In a separate replay callback I deliberately returned observations from the altered execution. With a goal flag and a final column-7 check, [`ColdSearch.Verify`](CopperPlay/ColdSearch.cs#L261) returned `Matched=3, Exact=true, Completed=true` for both. Requiring the actual masks to match in the second confirmation changed `Completed` to false while `Exact` stayed true.

This is the API’s documented trust boundary. [`EpisodeSearch.Observe`](CopperPlay/EpisodeSearch.cs#L84) expects a picture per input. The replay callback supplies the pictures checked by `Verify`. An endpoint check alone cannot certify everything the host did in between. The example simulates an incorrect executor. CopperScreen’s native execution was outside this test.

**Proposed regression tests**

1. In CopperPlay tests, add the two traces beside [ColdSearchTests](CopperPlay.Tests/ColdSearchTests.cs). Check that picture agreement and goal confirmation remain separate. Document the granularity of `Exact` and `Matched`. Keep the test synthetic and independent of file I/O.
2. In CopperScreen, test at the point where inputs are applied. Record the held mask and actual elapsed fields per run of identical controls, including interrupted holds. Compare that trace with the frozen plan, report the first divergent field, and require equality alongside replay and objective evidence for an imported route. A second log of the planned inputs would miss the error. Preserve original segment boundaries for picture checks.
3. Exercise the good join, an inserted neutral field, the altered middle interval above, a truncated last hold and an unchanged image after a wrong input against a boundary. The last case catches errors even per-tick pictures can hide. Keep tracing confined to diagnostics or private verification. No extra work in the CPU loop.

CopperScreen already records elapsed duration in `LongplayDirect.cs` and replays from a fresh machine in `LongplayCold.cs`. Extend those tests. The synthetic strip has a manual clock and establishes no Amiga timing or gameplay result.

## 2. Make prior attempts useful to the next player

**High value, small for reporting, medium for reuse.** Adopt the [lesson format](https://github.com/QM-Code/GrueBox/blob/5e80d83cf612df02e910077bee5f11f08f79879c/guide/teams/school.md) as an index over evidence. Start with a read-only summary in CopperScreen’s `tools/LongplayProbe/OfflineCold.cs`. It already writes the search tree, best route, replay checks and [failure archive](CopperPlay/ColdSearch.cs#L240). A useful first output is one entry for the best replay and one per distinct failure group, each linked to its example, rewind point and alternatives. If a route only reproduced a failure, say so.

| What a player needs | Source and rule |
| --- | --- |
| When to try it | Match game scope, opening, prerequisite, objective and controller configuration. Display a short visual cue. A similar screen alone cannot authorize replay. |
| What to do | Link an immutable revision of the native input trace. Preserve source run, event or node ID and author. Record any assistance. |
| How to check it | Show elapsed fields, matched inputs, expected outcome and independent review. Include the first mismatch or counterexample and one next test. |
| How reliable it is | Keep observation, repeat by the author and reproduction by another player separate. Track deterministic replay and goal confirmation independently of authorship. |

The [sample lesson](https://github.com/QM-Code/GrueBox/blob/5e80d83cf612df02e910077bee5f11f08f79879c/examples/lesson.json) illustrates why this matters. It treats three neutral ticks as a requirement. The counterexample above reaches the same end at the same time. Three neutral ticks are required to reproduce that **recipe**, but the endpoint does not establish that they are necessary to achieve the **goal**.

Use [PerformanceMemory](CopperPlay/PerformanceMemory.cs#L34) for exact-history recall. Its `Matches` accepts a matching prefix, so also check the full length before calling it a completed reproduction, as CopperScreen already does. Use [ProgressGraph](CopperPlay/ProgressGraph.cs#L109) for verified continuations. A lesson label alone must never create a verified edge. [SequenceMemory](CopperPlay/SequenceLearning.cs#L85) already separates training and validation. Replaying a single start under another name cannot supply independent starts. Keep specific moves inside [game scope](CopperPlay/GameLearningMemory.cs). Only abstract learning procedures belong in general memory.

**Measure the benefit.** Keep the existing [cold challenge](CopperPlay/README.md#offline-challenge-suite) untouched as a baseline. Run a separate assisted variant on paired, held-out starts with identical budgets. Compare current recall against recall plus one matching lesson. Track confirmed completions, median simulated fields to first confirmed completion among paired successes, failures at the budget, repeated mistakes and false promotions. Reject any cross-scope reuse or false promotion. Record seed and budget. Report synthetic and native results separately.

## 3. Treat interchange as a limited adapter

**Medium value if external routes are needed.** I validated all nine JSON samples against their [Draft 2020-12 contracts](https://github.com/QM-Code/GrueBox/blob/5e80d83cf612df02e910077bee5f11f08f79879c/schemas/README.md) with format checking. All passed. These probes show where validation has to continue in the host, as the guide specifies.

| Test input | Schema | Additional decision |
| --- | --- | --- |
| Single 31-tick route hold | Rejected | Respect the 30-tick maximum. |
| 21 holds of 30 ticks | Accepted | Reject 630 ticks against the 600-tick route cap. |
| 5 holds of 30 ticks in a practice decision | Accepted | Reject 150 ticks against the 120-tick turn cap. |
| Left and right simultaneously | Accepted | Reject using the actual device rules. CopperScreen already checks this. |
| Nine one-tick route holds | Accepted | Valid route, too long for one CopperPlay macro. |
| Lesson with more than 360 characters across the five text fields | Accepted | Enforce the combined limit before sharing. |

The [route schema](https://github.com/QM-Code/GrueBox/blob/5e80d83cf612df02e910077bee5f11f08f79879c/schemas/route.schema.json) contains a textual start and digital holds. It has no slot for an exact origin, edition, clock, controller profile or outcome digests. Keep those in a companion record bound to the exact route revision. Start with **export only** for compatible routes.

- Map button names through a per-device table. For example, `right` can mean `joystick/right` on a selected port. The slash is illegal in the portable name. Preserve simultaneous sets, repeated segments and explicit empty releases. Decline relative pointer motion instead of dropping it.
- Declare tick semantics and require a verified mapping to host fields. The diagnostic’s 60 Hz clock is specific to the strip. Never infer the mapping from display refresh. Splitting a native hold above 30 ticks changes picture boundaries. Keep the native history and revalidate the converted route separately.
- Apply the [portable limits](https://github.com/QM-Code/GrueBox/blob/5e80d83cf612df02e910077bee5f11f08f79879c/guide/teams/play.md) of 64 holds and 8 KiB per route along with the time limit. [InputMacro](CopperPlay/InputMacro.cs) allows eight segments, eight held controls and 120 fields **per segment**, with a separate caller-supplied total budget. Preflight the entire route before executing any chunk. Reject unsupported cases explicitly. Keep longer routes outside the active macro and checkpoint their cursor if supported.

## 4. Defer continuous play and additional agents

CopperScreen’s `QueueDirect` validates an empty queue, `ExecuteDirect` consumes it, and `GameLongplayCheckpoint` already bounds the saved tail. GrueBox adds [append during playback](https://github.com/QM-Code/GrueBox/blob/5e80d83cf612df02e910077bee5f11f08f79879c/guide/teams/play.md). First measure decision latency, time spent waiting for input and how much of that wait a verified continuation could cover. For paused offline search, reducing waiting time does not improve the planner’s decisions.

If continuous play becomes a goal, start with a host-owned queue of frozen, verified stretches. Use one clock owner. Plan asynchronously against a specific run, queue revision and predicted boundary. Reject stale replies after takeover, retry or divergence. Accept an append atomically only if it fits the budget and starting state. On uncertainty, hold at the boundary. Test pause/resume, cancellation, stale IDs, edits after enqueue, checkpoint restore and equality with blocking playback. Keep display pacing and model latency out of simulated time.

A [coach](https://github.com/QM-Code/GrueBox/blob/5e80d83cf612df02e910077bee5f11f08f79879c/guide/teams/agents.md) can initially be a lookup of a prior lesson. CopperScreen already filters predictions against the menu in `LongplayEpisodeTrials.cs`. [EpisodeSearch](CopperPlay/EpisodeSearch.cs#L322) can rank matching advice and keep evidence for and against it. [ColdSearch.Next](CopperPlay/ColdSearch.cs#L169) has its own ordering. Preserve the advisor-free cold path. Test advice in the assisted variant before adding another model call. No need for a room server, model SDK, generic command interpreter, game catalog or SQLite dependency in CopperPlay.

## Validation record

- Release build and test in an isolated copy using .NET SDK 10.0.405 and locked restore. **500 passed, 0 failed, 0 skipped.** A separate disposable xUnit probe using the built library and the two sample routes also passed.
- The queue simulation and JSON validation ran independently of the library. The probe used synthetic tick/column observations and a deliberately substituted replay trace. No GrueBox runtime was available in the repository. I did not run native media, live models, or a gameplay comparison. The projected benefits remain hypotheses until the paired evaluation.
