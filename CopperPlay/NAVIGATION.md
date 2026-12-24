# Learning navigation

## Luna-direct baseline

In a private game longplay, select **Luna-direct** before starting AI play.
Use a separate recording for this forward-only baseline. Starting it locks
the recording to direct controls. One AI move runs one macro. Play with AI
repeats until a stop, limit, help request or reported goal. Confirm completion
from the actual pictures. Direct mode bypasses skill memory and private trials.

Each request includes the objective, current and previous available pictures,
recent moves, field count and held controls. A macro contains up to eight
segments of 1–120 fields. Each segment specifies all held inputs together
and a one-time mouse displacement. An empty set releases everything. Pausing
the emulator between decisions adds no release field. Pause during execution
stops at a field boundary and cancels unplayed commands. A spending pause
preserves the pending response or queue for renewal. Checkpoints retain the
executed states and durations for replay. Older moves retain their release field.

Direct play has no separate lifetime input count limit. Each held segment
uses at least one of the 30,000 emulated fields available per recording.
The eight-segment limit applies to a single decision. Saved and queued
durations must fit together. Direct journals and verified routes allow the
original 256 KiB plus 512 bytes per available field. Older checkpoints use
the same format. Earlier builds may reject larger files.

For an offline regression, run LongplayProbe with
`--offline-long-route <opening> <recording> <ROM> <disk> <isolated folder> <objective>`.
Use a copy of the skill directory and a matching verified recording.
The probe appends single-field releases, saves a pending macro, and checks
the restored journal against the extended fixture. Keep test skills isolated
from real gameplay.

Run LongplayProbe with `--offline-direct <checkpoint> <new directory> <ROM> <disk>`
to test two scripted responses with a local HTTP handler and a replay check.

## Visual comparisons and semantic memory

In Luna-direct, enable **Recall observations** before the first move. For a
practice recording also enable **Practice with private alternatives**. In a
fresh performance recording leave practice off. These modes lock on first
use. The baseline uses neither option.

During practice Luna can request one to three distinct equal-duration input
states. The host samples each on a private copy and adds a release-all row.
Columns show the first, midpoint and final fields, dropping duplicate times.
The reported fraction of changed pixels compares each cell to release at the
same time. Luna sees the current image and the grid and chooses one row.
Only that row runs on the recording. A pending comparison survives restart
and budget pause. A comparison takes a second reasoning request.

Luna may attach one contextual claim and observation to a tested alternative.
An inconclusive assessment stores nothing. Memory retains up to 24 different
snapshot origins, with one observation per origin. Claim matching ignores
case and surrounding whitespace. Recall returns up to eight recent claims,
their latest evidence and counts. Confidence is (support + 1) / (total + 2).
This summarizes model judgments. It does not measure success probability.
Review the evidence for misleading interpretations.

The checkpoint pins its own memory. New recordings load shared observations
from CopperPlay.skills in the recording directory, keyed by SHA-256 of the
starting machine snapshot. Identical starting states can share observations
across sessions. Different starts are isolated even within the same game.
Use a separate folder for independent trials.

LongplayProbe supports `--direct-practice` and `--direct-recall` with the same
arguments as `--direct` followed by a shared memory directory. Use distinct
output directories. The offline direct test includes interruption, comparison,
commit and recall with a simulated assessor. For an isolated visual check use
`--offline-comparison <recording> <ROM> <disk> <step count> <new PNG>`.

## Learning from verified performances

Forward Luna-direct with recall enabled remembers successful recordings.
When the player model reports a goal, a separate review request checks the
previous and final pictures. The reviewer must cite the final image and
provide evidence. This request shares the existing spending limit. An
unconfirmed result leaves the previous demonstration intact.

A demonstration contains the exact objective, starting snapshot digest,
input states, durations, expected picture digests and evidence. It lives in
CopperPlay.skills beside the observations. A shorter verified recording can
replace a longer one. The next matching run uses these inputs locally and
compares every resulting picture. One AI move advances one learned segment.
Continuous play returns to the planner on divergence without rewinding.
A fully matched demonstration needs no new reasoning requests. Disable
recall on a fresh recording to measure independent performance.

This is episodic recall. All recorded steps, including unsuccessful attempts
and menu navigation preceding success, are retained. The demonstration does
not supply a route for different starting states or different objectives.

For a previously reviewed recording, LongplayProbe supports
`--offline-verified-performance <recording> <ROM> <disk> <memory folder> <verified final digest> <evidence>`.
Only use this import after independently reviewing the pictures. The tool
checks the supplied digest, reproduces the recording and tests recall from
the original state without network access.

## Incremental practice

For a fresh recording, set the new objective and select Luna-direct and
recall. Enable practice for retries or leave it off for forward play. Enter
the exact previously verified objective in the optional starting objective
box. Use the same opening state and shared memory folder. LongplayProbe
accepts the prior objective after the memory directory in both
`--direct-practice` and `--direct-recall`.

The prerequisite must replay exactly. Practice saves a private snapshot at
its end. After a new action the planner can return retry with empty actions.
Retry restores the machine and held controls, keeps semantic observations
and spending, and reports the last four attempt summaries to the planner.
Resuming reconstructs the snapshot from the recorded prefix and checks it
against the stored prerequisite. Keep the prerequisite file available.

Forward play retains the boundary picture without creating a retry state.
Both modes require new input beyond the boundary and a separate review
citing the final picture. The reviewer also sees the starting and previous
pictures. Practice replays every segment before promotion. Forward play
uses the uninterrupted recording. Only the new section contributes to
the new trajectory outcome.

Each extension retains the earlier objectives, evidence, input boundaries
and picture digests in order, sharing one action history. Legacy routes
supply their final checkpoint. The prerequisite stays available separately.
Use the new objective for recall from the opening or as the starting point
for another section. Existing recording limits apply to the combined route.

For offline validation use `--offline-section <opening> <continuation> <ROM>
<disk> <isolated folder> <prerequisite>` with a disposable copy of
CopperPlay.skills and at least three recorded moves after the prerequisite.
The probe promotes test milestones in the copy only. These establish
deterministic replay and carry no claim of game progress.

## Partial progress and time trials

In recall-enabled play, each completed or explicitly failed attempt contributes
up to 128 picture and input samples across its active section. The last two
transitions are excluded from pace comparisons. Memory retains up to 12 runs
per opening and compares runs with matching objectives and prerequisites.
A retry begins a fresh trace. The outcome predictor still uses its short tail.

A tentative faster stretch requires similar starting pictures and two later
distinct visual landmarks in the same order. Ambiguous repeated pictures are
excluded. Different starting inputs must be associated with an elapsed-time
difference of at least 12 fields and 15 percent. CopperPlay can offer the
faster input to the planner and include it in private practice trials.
Repeated scenery and unrelated changes can mislead this estimate. A pace
lesson cannot certify progress, replay a route or promote a checkpoint.

To challenge the first checkpoint, start a fresh recording with Luna-direct,
recall and practice enabled. Use its exact verified objective and leave the
starting objective empty. The planner receives the verified time and, while
the observed prefix matches, the next reference inputs. It can depart from
the route. A candidate requires independent confirmation and exact replay.

For a verified first objective, time trials infer a setup boundary from the
recorded picture digests and control changes. After the last sustained
static screen, CopperPlay looks for eight distinct observations with varied
controls. It hands over on the first new picture in that interval. Animated
menus or pauses during gameplay can fool this heuristic. If the evidence
is insufficient, practice starts normally. No game-specific screen or
control identifiers are required.

The emulator replays all earlier inputs, including any earlier unsuccessful
gameplay in the verified recording. Every picture digest must match. This
avoids reasoning calls for the lead-in, but still costs emulation time.
A retry restores the private snapshot at handoff with the held controls
intact. Learning starts there, and the original budget and recorded prefix
are retained. Forward recall and explicit checkpoint practice still replay
the complete prerequisite.
Among verified performances for the same opening and objective, fewer elapsed
fields win. Fewer input segments break ties. Previous routes are archived
for recordings that still depend on their original boundary. A shorter
recording can also reflect an earlier observation of the same crossing.

For an offline comparison use LongplayProbe with
`--offline-partial <verified prefix length> <held-out folder> <training folder> <training folder> ...`.
Use recordings of the same task. The probe checks the common recorded prefix,
reads numbered screenshots and evaluates the held-out folder after training.
It does not modify the source memory. For a first-checkpoint timing check use
`--offline-pace <opening> <continuation> <ROM> <disk> <isolated folder> <verified objective>`
with a copy of CopperPlay.skills. It samples the final hold for inspection
without changing the verified route. When setup is detected it saves the
handoff picture and checks restoring practice after one additional input.

## Combining stretches across attempts

Recall-enabled practice looks for two traces of the same objective and
prerequisite with a common start, intermediate picture and later target.
It combines the faster approach from one trace with the faster exit from
the other. Repeated scenery, missing inputs, relative pointer motion,
extreme time ratios and indistinguishable controls disqualify a candidate.
A combined macro spans at most eight inputs and 240 fields.

The host privately runs the candidate from the current snapshot. It checks
the picture at the switch and at the target. When needed it tries shifting
the switch earlier or later without changing total duration. For acceptance,
the endpoint must be closer to the target than both original sequences
and the proposed macro at the same elapsed time. The comparison extends
a short proposal by maintaining its final held controls. Only accepted
sequences enter the normal interruptible input queue. Other decisions
continue through ordinary practice optimization. Visual alignment remains
a hypothesis about progress. Independent verification is still required
to save a completed route for forward recall.

Use LongplayProbe with
`--offline-combine <boundary> <held-out folder> <opening> <ROM> <disk> <new directory> <training folder> <training folder> ...`.
Supply runs for the same task and verified prefix. It learns from training
screenshots in isolation, simulates combinations during the held-out replay,
then executes only the actual recorded inputs to check every picture digest.
It reports candidate acceptance without claiming the resulting route wins.

## Predictive feedback

Recall-enabled direct play learns from independently confirmed successes,
practice retries and explicit model reports of terminal failure. A help
request, a pause and an interrupted command supply no outcome. The memory
uses the starting snapshot digest and stores the most recent 16 runs per
outcome. Keep the versioned trajectory files with the checkpoint. They pin
the predictions used by a pending request.

Each example contains the scene summary, its change since the preceding
decision, the complete held input and duration, and the next scene summary.
Only the final 600 fields (up to 64 transitions) contribute. Similar scenes
vote once per recording for each input and duration. Later events carry
more weight. Scores measure associations with outcomes, not causation.
Luna gets ranked predictions. For a risky first hold the host halves the
duration and discards the rest of that proposed macro to ask for fresh
feedback. Verified replay and explicit comparison trials keep exact timing.

To seed a new memory from reviewed recordings, run LongplayProbe with
`--offline-trajectories new-folder held-out-failure success failure [failure...]`.
Each input folder needs direct.game-longplay and the corresponding numbered
PNG observations. Only use recordings with an independently checked outcome
and intact pictures. The report compares squared prediction error with
persistence on matching controls. The output includes the held-out failure
only after scoring. It never replaces an existing trajectory file.

## Motion and control history

CopperPlay fits a small regularized linear model of the next change in
picture features from stored pace samples for the same opening, objective
and prerequisite. It tracks feature velocity over 12 and 60 emulated
fields, their difference, uninterrupted button holds, decaying control
history, press and release transitions, and relative pointer impulses.
These are visual estimates. Scrolling and camera movement can still be
confused with movement of a controlled object.

Training uses consecutive observations only. Gaps reset the trace.
The live trace is reconstructed by replay and reset at practice boundaries.
No new model file is needed. The predictor falls back to the existing
trajectory estimate without two matching runs and 24 training samples,
for unseen control sets, relative pointer commands or missing history.
It adjusts displacement estimates without changing outcome labels.
When matching pace examples and route joins, CopperPlay compares the
predicted movement under the same picture and input with different histories.
Private emulator comparisons still decide whether to use a combined route.

For offline evaluation use LongplayProbe with
`--offline-motion <boundary> <held-out folder> <training folder> <training folder> ...`.
Use distinct recordings from the same task and verified prefix. Each test
input is scored before its resulting picture enters the trace. The report
compares summed squared feature errors for the full model, the same model
without the extra motion and control history, and stationary predictions.
A second comparison uses only inputs also covered by the original trajectory
predictor. These metrics do not measure verified gameplay success.

## Anticipatory feedback

CopperPlay rebuilds a predictor from the pinned trajectory memory whenever
the session opens or learns a new outcome. It samples the recent picture
history at 60 and 30 fields ago and now, interpolating between observations.
It compares the current picture and both changes with earlier histories.
Only the closest match per episode contributes, with at most six episodes
and at least two required. Similarity weights shrink toward the prior rate.

An event means both the 60-field and 120-field future pictures differ from
the current picture by more than the training median of the smaller of those
two distances. This proxy can include camera movement or irrelevant visuals.
It cannot establish danger, progress or the causal effect of a control.

At a forecast probability of 0.65 or higher, direct mode with memory provides
an advisory warning and any matching successful example. A warning alone
does not interrupt a held input. Verified replay bypasses this policy.
No additional reasoning request is made to compute a forecast.

### Learning when to respond

When a warning has enough remaining time, practice compares continuing the
held set with up to two alternative 30-field pulses. Each pulse is tried
immediately and after 60 fields, returning to the held set for the rest
of the 120-field window. All branches start from one snapshot. They compare
similarity to successful versus failed episode endpoints at 90 and 120
fields, weighting the later observation twice. Unsupported endpoints are
excluded. These scores are proxies and cannot verify control or completion.

The pinned trajectory file keeps up to 128 comparisons including negative
results. Replay of a given action prefix cannot multiply votes for a pulse.
Practice can choose the best measured pulse when it beats both waiting
and continuing by more than 0.025. Forward play uses the five nearest
matching observations with the same held set and recent visual motion.
An automatic pulse requires at least two supporting prefixes, a majority,
a supporting nearest example and a weighted margin above 0.025. Prefixes
can be correlated within a run. Decisions only replace a plan that continues
holding. The agent observes again at the end of the pulse. Relative pointer
movement and planned switches bypass the timing override.

Use LongplayProbe with
`--offline-timing <opening> <continuation> <ROM> <disk> <folder> <prerequisite>`.
Copy the training CopperPlay.skills directory into a disposable folder first.
The probe follows the recording to a warning, proposes continuing the held
input, then uses recorded actions between warnings on the resulting branch.
It checks up to four warnings and replays the committed branch from the
verified boundary. The probe writes to the disposable learning directory.

Run LongplayProbe with
`--offline-anticipation <trajectories.json> <latest direct.game-longplay>`.
It verifies the latest recording identity and tests each eligible trajectory
using only earlier retained episodes. Brier scores measure squared probability
error against observed events. Lower is better. The baseline uses the training
event rate. Adjacent windows overlap and are not independent trials.

## Continuous trajectory optimization

Luna-direct practice automatically searches on eligible move responses when
both successful and failed trajectories exist and nearby observations suggest
alternatives. Relative pointer motion, explicit comparisons, verified prefix
replay and forward performance bypass search. Each candidate starts from the
same private snapshot. The search compares the proposal with learned holds,
switches and the previous winner's unused inputs, then adjusts switch timing.
It tests up to eight distinct sequences over at most 120 fields each.

At three common times CopperPlay compares the picture features with the
nearest recorded endpoint in each episode. It averages each outcome class
separately and weights later observations more heavily. Unfamiliar pictures
receive the lowest value. Visual similarity can reflect incidental scenery.
Only a gain above 0.025 changes the proposed strategy. Otherwise normal
predictive feedback applies. A winning alternative runs until its first
switch or the first observation time, whichever comes first. The checkpoint
retains its remaining inputs as candidates for fresh evaluation. Section
retries and explicit comparisons clear them. Only committed moves enter
the recording. Private trials make no API calls and cannot verify a goal.

To exercise the search offline, copy the matching CopperPlay.skills directory
into a disposable folder. Run LongplayProbe with
`--offline-optimization <opening> <continuation> <ROM> <disk> <folder> <prerequisite>`.
Use a continuation with at least four moves after the verified prefix.
The probe compares live observations before and after search, replays the
committed actions from the boundary and checks that forward play skips search.
The retry writes learning data to the disposable copy.

## Navigation agent

The opt-in navigation modes in CopperScreen and LongplayProbe share LearningRun.
The library has no API, emulator or storage dependency. Its inputs are a compact
description of a raster, audio level, the device menu and observations of its own
actions. An adviser can nominate a recent view as a target or leave it unresolved.
A hypothesis describes a possible aim, prediction and reason to reconsider. The
local learner currently tests similarity to the proposed example. It does not
interpret arbitrary sentences as reward functions.

## Two independent scopes of learning

Hosts should identify each game edition and control configuration with
GameMemoryScope.Fingerprint using a stable identity they have verified.
Persist the physical SkillMemory in a GameSkillMemory envelope and check
its scope on load. A new scope starts with empty physical memory. A
checkpoint in that scope retains Navigation.LocalMemory. Do not copy
physical sensory examples, control bindings, routes, or recovery sequences
from one game to another merely because their names or genres are similar.

GeneralLearningMemory contains only hashed verification identifiers, a
procedure category (discover control, vary duration, recheck control) and
the confirmed outcome of an independent verification. It retains at most
512 observations and rejects duplicate evidence. It does not contain input
names, pixel data, durations, routes or game-specific tactics. It estimates
a cautious preference only after evidence from at least two other games,
weighting games equally. The active game is excluded. Where the mechanical scope includes a device or firmware configuration, use the same verified title-level ProcedureScope across configurations. It breaks a tie
between exploration candidates after current-game evidence, never bypasses
a local response check, and measures repeatable response discovery, not
completion of a game goal.

The host owns the storage, actual media identity and omission experiments.
If the identity is unknown, isolate by exact start snapshot rather than
guessing a title. Old unscoped memory cannot safely be assigned to a game
without provenance; preserve old recordings but do not load ambiguous
memory into new games.

## Current-game exploration and transferred knowledge

Only the reusable Navigation.Memory should be carried to another game.
Navigation.LocalMemory collects observations of the actual physical inputs
chosen by the active navigation; it is saved with the running navigation
checkpoint, not promoted as a separate transfer store. An older navigation
snapshot without local observations rechecks its controls conservatively.

Exploration ranks uncertainty, improvement and previous trials from local
evidence. Transferred visual predictions can break a tie in favour of a
possible effect but cannot lower a control's rank merely because it was
tested in another game. Recovery must first observe the current session
before a transferred response can be chosen as a recovery candidate.
Goal-directed predictions and bounded, visually checked route corrections
can still reuse previous experience. None of these signals proves progress
or a game objective.

## What changes with practice

SkillMemory keeps up to 128 recent and 512 sampled older transitions. It predicts
the sensory delta for a motor and duration using nearby observations and a
recurrent trace of change. Navigation estimates which actions tend to precede
further variation, retrieves actions that reached similar observations and looks
ahead two steps in the model. During a run it can reconsider input bindings when
a different action repeatedly predicts the observed outcome better. These are
local estimates. A large sensory change cannot establish successful gameplay.

Physical control history is independent of tentative bindings. In older
performance snapshots the host pairs the last accepted observations with the
corresponding recorded inputs. During practice, a wait and two inputs run for
the same number of fields from the same snapshot. Repeated omission comparisons
take priority over ordinary visual change, which can include unrelated motion.

CopperPlay compares recent visual change with the typical response of a
previously effective control. A sustained drop triggers a bounded retry or a
sequence that restored activity in a similar scene. It checks two successive
windows before retaining a recovery and can also learn preparations followed by
different inputs during ordinary exploration. Sequences, their starting and
ending observations, and physical control evidence travel with SkillMemory.
The active attempt, recent failures and the remaining sequence stay local to
Navigation. A return of visual activity is a working hypothesis. It cannot
establish progress toward a checkpoint, hazard avoidance or a return to a path.

## Movement and course recovery

RecoveryState measures sustained changes in the picture. CourseTracking
separately looks for a coherent corridor in a small raster. It estimates the
band's appearance, width and orientation from the scene. The navigation policy
tracks displacement in fractions of the observed width and measures the shifts
that follow physical inputs. Three displaced views trigger correction. Corrections
alternate with ordinary control, using short bursts and current drift to avoid
continually steering past the target. An absent or unreliable band leaves the
ordinary policy in control.

A course return requires five consecutive aligned observations with low lateral
drift, local motion and at least four distinct interior patterns. Stationary
palette cycling, isolated flashes and increased activity elsewhere are insufficient.
The model retains repeated corrections that reduced displacement during a
confirmed return. Only the orientation, physical motor, measured shift and
source identifier are eligible for transfer. Local observations supersede a
transferred prediction. The course profile and unfinished return stay in the
session snapshot. Older recordings can rebuild a profile while replaying
the accepted prefix during restoration.

A corridor is a visual hypothesis. This method assumes the controlled viewpoint
is normally near the middle of the visible play area. A moving background or
an unrelated band can fool the tracker, and a view without a stable corridor
may supply no guidance. A return cannot certify progress toward the game
objective. Independent completion review remains separate.

The performance driver takes one input at a time through the ordinary recording
path. It has no branch or preview operation. Deliberate waits and release fields
advance the game. Practice additionally tries three branches from the same
snapshot before each recorded input. The first implementation samples just
the final audio buffer per action. It can miss short sounds. The model uses
coarse image moments and has no robust semantic representation of objects.

The Checkpoint v2 reader also accepts v1 recordings. Each working checkpoint
references its private learning snapshot by SHA-256. Keep the matching .skill
files beside it. The previous checkpoint is saved separately. The shared
CopperPlay.skills directory in the same folder holds transferable sensory
examples. The host offers only controls supported by the current device. Historical
recordings retain their original inputs for deterministic replay.

Practice compares each control and duration against an equal wait at five
distinct recording prefixes. Two comparisons estimate visual response. The
prediction must beat both zero effect and any prior estimate on average and
on at least two of the three remaining comparisons, without increasing error
on the prior validation set. Each accepted response is stored separately from
the dynamics decision. Dynamics needs at least eight held-out examples,
weights each motor equally and checks for regression per retained motor.
The practice log records each decision. Validation tests prediction accuracy. It cannot certify
navigation or guarantee retention. Use a separate directory for an independent
experiment. Each new grant has a local ledger in CopperScreen user data, and
copies carrying the same experiment identity must match its revision.

## Stopping and resuming

Live navigation estimates input from the serialized request length, counting
one token per byte including encoded pictures plus 2,048 tokens for framing.
The estimate caps at 272,000 input tokens and falls back to this cap for
unknown lengths. It reserves all 1,800 output tokens and protects a further
USD 0.20 for Astra or USD 0.0025 for Luna as a review buffer.
The full review payload must still fit before dispatch. Standard synchronous
pricing per million input, cached input and output tokens is USD 8, 0.40 and
40 for GPT-6.3 Astra and USD 0.10, 0.01 and 0.50 for GPT-6 Luna.
Source [OpenAI pricing](https://developers.openai.com/api/docs/pricing).
Cached tokens are a subset of input. The checkpoint stores aggregate token
counts and the last 28 request records. Ledger-backed runs also keep numbered
receipts in the experiment's .usage directory. Prices estimate reported usage
and do not establish an invoice. Unsettled reservations and legacy allocations
remain separate. Renewing a grant retains cumulative usage. Navigation counts requests for reporting only. A request that does not fit pauses before
dispatch. Reported usage replaces the specific amount reserved at dispatch.
Estimates use the host's configured rates. No provider billing guarantee is implied. Uncertain requests remain
reserved. Never start a new batch to resolve a lost response. If the checkpoint
and ledger disagree, stop and retain both for reconciliation.

On the desktop, enable Learn navigation and optionally Practice. The objective
can be blank. A renewal requires the explicit authorization button. The live
console modes --navigation-practice and --navigation-performance take a working
checkpoint, ROM and disk and update that checkpoint in place. The optional
--budget-usd option takes a USD amount for a fresh navigation session. It
cannot replace an existing grant. The --authorize-renewal flag on a paused
session authorizes the default saved
dollar limit. Supply an explicit additional USD amount after the flag to
replace that allocation. Previous charges remain in the ledger. The recording
still stops at 256 moves or 30,000 fields.
A performance cannot resume in practice mode or the reverse.

For an incomplete strategy response with confirmed usage, use
--acknowledge-incomplete followed by its recorded response ID. This retains
the charge, previous aim and recording, then continues on the same budget
without asking again at that observation. Uncertain usage, missing prior
strategy, pending review and mismatched response IDs block this operation.

## Offline validation

Run dotnet test CopperPlay.Tests/CopperPlay.Tests.csproj -c Release. Setting
COPPERPLAY_CURVE to an output file records the development experiment.
The development split uses three practice seeds, 0, 768 and 3,072 practice
fields, and ten evaluation courses per seed. The simulator advances four
fields per decision for 48 decisions. Its private scoring requires at least
34 units of progress with fewer than six off-path periods. The scripted
adviser nominates the initial observed picture. This evaluates control
transfer under an externally fixed strategy. It does not test independent
discovery of the objective or quality of live advice.

The original paired evaluation uses COPPERPLAY_SEALED pointing at a new
file and filter FullyQualifiedName~PairedTransfer. The test only runs the
comparison when this variable is supplied. The course family has been
exposed and must be replaced for a future qualification after tuning.
The 20 pairs reset memory before each attempt and use identical initial
conditions. The frozen result was 2 fresh and 20 practised finishes with
a 3,072-field practice budget. The separate real-game gate remains open.

Run the built LongplayProbe with --offline-learning followed by a checkpoint,
new report directory, ROM and disk. Repeat in a second process with
--offline-learning-restore and the same arguments. No credentials or network
are used. These modes compare replay digests and recorded inputs across a
pause, explicit simulated renewal and the uninterrupted reference. They do
not try to solve the games.

For a separate offline comparison use LongplayProbe with --offline-recovery,
a recorded checkpoint, ROM, disk, prefix length, number of new decisions and
an unused output directory. It requires the archived .skill snapshot at the
chosen prefix. It replays only the prefix, matches its digest and learning
state, and then runs the selector with the last known hypothesis and no new
advice. It writes the resulting frames and report outside the source session.
This diagnostic is excluded from scored gameplay and never promotes skills.
## Refining a verified route

Continuous direct practice searches adjacent pairs of four-input sections.
Detected setup, earlier checkpoints and the final two inputs stay protected.
Windows with relative pointer motion are excluded. The cursor moves backwards
one section at a time. Isolated or constant-control sections use timing-only
search. The cursor is local to the objective, origin,
handoff and input count, so promoting a shorter timing can advance practice to
another section. Each pending edit is tied to the full original route digest.

Each pair tests up to ten plans. Private emulator copies shorten holds in
both sections and borrow neighboring held sets, testing single and combined
changes. Each variant plays the original suffix from its own resulting state.
The shortlist checks normalized RGB differences at both section ends, halfway
through the suffix and at the end. Connected trials also check for small,
high-contrast details newly visible against a previously uniform background.
Losing most of that signal disqualifies a candidate even if overall image
error is small.

Pace is estimated at hold ends. A single persistent, reversible numerical
display can serve as a proxy. Without a usable reading, three-frame motion
tracks contribute when sufficiently stable on the reference and free of
detected camera scroll. Each section needs two usable samples. Relative changes
are clipped and weighted by reference hold duration. The weaker section gets
70% of the combined weight. The next two to four unchanged holds are checked
for delayed losses, including a large drop in the last available paired gauge
reading at the end of that interval. A small penalty per control substitution
favors the verified inputs when the benefit is marginal. Steering substitutions
require at least two comparable follow-through readings with no detected
reversal or speed drop greater than 10%. Missing evidence leaves timing-only
changes eligible. These heuristics
cannot identify physical speed with certainty, establish the exact time of
an event or prove completion.

The selected attempt is journaled at input boundaries. Promotion requires
independent visual review, exact replay from the origin and a better duration.
An incompatible search leaves the verified route intact. Forward recall never
runs this search. Short routes without eligible sections retain normal practice.

LongplayProbe --offline-refine uses the same arguments as --offline-pace.
Use an isolated copy of the skill directory. It checks the setup, edit bounds,
neighboring control provenance and deterministic replay, and saves candidate.png without
calling the model or promoting the result.

## Learning beyond the last verified objective

Continuous direct play with a verified prerequisite can reuse a partial route
when the next objective has no verified demonstration. Failed and successful
attempts contribute visual anchors through the existing outcome learner.
The model compares runs for the same origin, objective and prerequisite.
It finds reciprocal nearest pictures and a time-ordered sequence with bounded
local timing distortion. At least four later matches and a consistent lead
at the last three are required. The model skips gaps, relative pointer input,
and the end of each recording. These comparisons estimate progress toward
a similar view. They cannot establish distance, physical speed or completion.

The bounded progress library protects up to three strong pairs from ordinary
age-based eviction. A separate .stretch.json file stores an exact simulated
prefix for the particular verified approach and goal, including its source,
comparison peer, practice round and observed frame digests. Practice tries
the incumbent, a shorter hold and, where possible, a neighboring control.
Edits rotate upstream. Each candidate has to follow the original landmark
sequence including the final approach. Reliable motion tracks can veto a
loss of momentum. Forward use requires the same verified boundary and
checks the digest after each hold. At the frontier, mismatch or an unfamiliar
situation the regular decision loop resumes. An explicit retry explores
without automatically repeating the same prefix. No partial result is
written as a verified performance.

When refining the earlier objective, the simulator also plays up to 12
learned holds past the boundary, stopping after the first hold that reaches
180 fields. It compares trajectory drift and motion against the reference
continuation. These extra fields are private and excluded from the recorded
time. Existing review and exact replay rules still apply.

For offline comparisons, LongplayProbe --offline-journey accepts an opening,
ROM, disk, new output directory, source CopperPlay.skills directory, and two
or more recordings with a common verified prerequisite. It checks every
recorded digest, imports the attempts as unverified, practices locally and
compares a new forward replay. The output directory contains a standalone
skill library and frontier.png. Use --offline-journey-repeat with a fresh
destination, the prior output CopperPlay.skills directory and one recording
for goal metadata to exercise another practice round. No model is called.

## Demonstration learning and recovery

Continuous direct practice learns from an existing verified performance at
the exact gameplay handoff. The policy is stored beside the performance,
keyed by its complete input and outcome history. A changed route needs new
training. Private replay must reproduce every reference digest before any
training result can be saved. Earlier verified boundaries stay protected.

The policy associates pairs of 32 by 20 luminance observations with the
demonstrated controls. Practice selects up to twelve sites with stable held
controls. It substitutes other held sets from the same demonstration for one
hold and compares possible responses on private copies. The next three
observations are scored against the teacher with increasing weights. An
example is retained only for an improvement greater than 15 percent. This
is a visual tracking criterion, not a reward or proof of task success.

Continuous forward play retains exact recall when available. After a
same-duration deviation it compares recent controls, appearance, duration
and visual differences against learned examples. When the held control
still matches but the picture drifts, a substantially closer pair of
observations can suggest another demonstrated action. Forward execution
does not load or branch emulator states. Unfamiliar pictures, changed
timing or relative pointer actions return control to the normal decision
loop. A recovered performance requires independent review. Matching a
final picture alone cannot promote a changed trajectory.

If the final three held sets agree, the ending remains visually close and
a newly appearing high-contrast detail is missing, the controller can
continue the last hold in bounded increments for up to one more maximum
hold duration. Each increment is journaled. This only changes when to
request review. The comparison receives the same additional fields.
Visual errors in the probe cover the original aligned sequence only.

LongplayProbe --offline-teacher takes an opening, ROM, disk, unused output
directory, skill directory and matching verified recording. It reports
error with and without feedback after the same held-out substitution.
The optional --transfer selects a test point more than four inputs from
each training intervention with equal disturbed and response durations.
Both tests see the original demonstration, but the disturbed test state
is excluded from correction training. Inspect uncorrected.png and
recovered.png for goal evidence. A deterministic journal replay establishes
reproducibility only. This command makes no API calls.

## Interaction experiments

A direct practice comparison also uses its first two proposed inputs A and B
(one proposal is repeated) in a separate matched experiment. Four private
copies start at the same emulator snapshot. Each runs two timed input slots
and a release lasting the sum of the two slot lengths, clamped to 24–120
fields. A missing input releases controls for its entire slot.

| Branch | First slot | Second slot | Follow-up |
| --- | --- | --- | --- |
| Control | Release | Release | Release |
| A only | A | Release | Release |
| B only | Release | B | Release |
| Pair | A | B | Release |

The assessment sees the three end-of-slot images per branch, plus tentative
counter series when all twelve readings match uniquely. It can supply one
visible quantity or binary event and the direction of improvement, or abstain.
Identical pictures must receive identical readings. Raw observations are
retained for up to twelve experiments alongside semantic memory. Only the
chosen original input is executed. Forward play can recall the results without
simulating alternate histories.

At each horizon the learner subtracts the control reading and orients each
difference so that positive favors the declared objective. The extra effect
is the pair difference minus both individual differences. It measures how
much preceding B with A changed its observed effect. It can be negative even
when the pair helped overall. Recall groups exact ordered inputs and metrics
within a similar visual context and objective, counting opposing results from
distinct snapshots. The result is tentative. A different path can change
several things at once. These trials isolate input effects and do not by
themselves establish the identity or function of a particular object.

Offline comparison writes a second image with the suffix .interactions.png.
The simulator tests cover delayed benefits, harmful combinations, independent
effects and conflicting observations. Offline direct tests use scripted
assessments and do not evaluate the accuracy of a live visual model.

### Residual motion after a deviation

When a demonstration input has resumed, DemonstrationPolicy compares two
successive observations with their corresponding reference images. It
estimates small translations from image gradients on both axes. If both
offsets agree, a short upcoming pulse could amplify the remaining drift.
CopperPlay can replace that pulse with the baseline controls from a pair
of successful reciprocal experiments. The experiments must show opposite
image shifts and agree on the baseline. The planned duration is preserved
by this substitution. Pace adjustment still runs separately.

This uses existing lesson observations and needs no trials at the new
location. A textureless image, a direction reversal or a large mismatch
provides insufficient evidence for this adjustment. Scrolling layers and
animations can still mimic displacement. Check the end state separately
from replay determinism and average image error.

## Long-range course recovery

During demonstration practice, CopperPlay looks for a unique persistent
horizontal or vertical gauge with repeated rises and falls. It is an optional
pace proxy. A gauge can represent other things, such as a resource, so
missing, ambiguous and one-off readings are not speed evidence. Forward
recovery can stretch a hold when a sustained gauge deficit agrees with
ordered visual evidence of lag. This is bounded to 40 percent per hold
before integer rounding and two maximum hold durations overall.

At the first changed input in practice, a matching trained policy can also
rehearse a longer correction. Private emulator copies compare demonstrated
control combinations and timing shifts over up to nine inputs. Timing
edits redistribute fields between two holds. The first altered observation
is excluded from scoring because its deadline can differ. The remaining
observations compare course, delay, motion loss and repeated gauge deficits.
A new plan must improve the score without increasing estimated delay.
Four inputs are committed to the private trajectory before replanning.

A .recovery file is a candidate for the exact recorded deviation, keyed
by its prefix including the changed input. It also checks the demonstration
hash and every expected frame digest during forward recall. A change to
the prefix cannot borrow that rehearsal. A recovered run still needs
independent goal review before promotion. Practice can be substantially
slower than forward replay.

LongplayProbe --offline-teacher also accepts --rehearse after the optional
--transfer flag. --transfer isolates a perturbation away from teacher
training sites. Adding --rehearse deliberately lets the practice search
see that perturbation before a fresh forward test, so the resulting score
measures a practised recovery. Without --rehearse the controller relies
only on the demonstration and other training sites. The comparison receives
the same number of fields. Compare the images as well as mean tracking
errors, especially if timing changed.

For diagnostics, --offline-drift takes an opening, ROM, disk, new directory,
policy file and recording. It checks the replay against the journal and
writes images and trace.jsonl for comparing pace across runs.

## Adapting a demonstration during forward play

RecoveryClock accepts holds from half to twice the demonstrated duration
and bounds accumulated timing error. A counter-pulse first matches actual
exposure. A shortfall can be filled with the demonstrated baseline before
a sustained correction. Other holds gradually settle the difference. Pace
adjustments for lost speed remain separate.

PointerTarget learns a small patch of pixels that translated with a move
and estimates input scale on each axis. The forward controller searches
along the observed offset, including partial travel near a boundary.
A confident match permits a relative move before the demonstrated press.
The two inputs share the original time allowance. Missing evidence or an
insufficient press window stops the correction. Targets belong to the
recorded route and raster size. Older policies contain no targets.

ObjectiveRecovery compares ordered, changing views within the current
verified section. It ranks the next demonstrated controls using visual
agreement, their observed effect relative to the endpoint, and remaining
time. Conflicting alternatives with similar scores are rejected. This
can guide recovery toward an existing objective. It cannot certify success
or infer a winning route from an unverified recording.

RouteAlignment keeps a forward input journal separate from the position in
the demonstration. Four moving views must agree on a stronger earlier match
in the current section. At least three individual views must improve.
Only controls supported by successful correction lessons may be repeated.
A single adjustment covers at most one maximum hold and the overall allowance
is three maximum holds. Realignment clears stale pace observations while
retaining time already spent. No state is restored during the attempt.

For a truncated initial input, two distinct training sites must agree on a
reciprocal correction before the controller can transfer it without a close
appearance match. This fallback requires the same demonstrated baseline
on both sides of the disturbance and still rejects unknown scenes.

CopperPlay 0.5.0 supports checkpoint recovery and sustained pace.
CopperScreen enables both with its default 0.5.0 package reference.
RecoveryClock, RecoveryPace and RouteAlignment preserve the timing offset,
spent allowances and recent views across checkpoints. The host saves these
with the demonstration cursor and any remaining input segments. Never
replace a published package in place.

### Learning from partial runs

NearMiss uses repeated input combinations from earlier runs that reached shared
visual landmarks sooner. During practice it compares short substitutions for a
held input on private snapshots. The original and alternative get equal time,
including a common follow-up that checks for delayed losses. A rising visual
gauge is only a pace proxy. Scene disagreement or missing evidence can veto a
change. The follow-up is never queued for execution.

SustainedPace integrates a relative gauge reading between samples using
elapsed emulated fields. NearMiss checks each promising pulse under the
same follow-up, ranking by the mean over the combined window with a scene
error penalty. AvoidableFields estimates how many fields of movement the
original lost at the winning branch's mean pace. This estimate uses the raw
means before the penalty. It is unavailable without an accepted alternative.

PaceWindow groups adjacent identical controls and pointer deltas. It reports
the rolling mean and the current hold's mean, entry and exit as fractions
of the gauge extent. LostFieldsAtEntry is the duration multiplied by the
positive fractional drop in mean pace from entry. Zero entry leaves the
estimate undefined. A missing reading breaks the integration window.
PaceReader can recover a transparent fill against changing scenery using
colours from prior clean frames. Practice branches cannot train the reader.

PaceMemory keeps up to 64 corrections. One observation authorizes reuse at an
exact match. Transfer within the section requires two distinct matching sources
that agree on the controls, with similar recent motion and gauge readings.
For unfamiliar hold lengths, at least one example must also be a close visual
and motion match. Holds outside a factor of two are excluded. The learned
fraction of each hold is weighted by similarity and rescaled to the proposed
duration, capped by the longest supporting pulse. Conflicting controls veto
the transfer. The host spends the remaining time on the original input. Forward
execution uses stored evidence without rewinds. These local comparisons do
not certify a checkpoint or replace independent outcome verification.

### Forward feedback

Each NearMiss instance owns a PaceFeedback monitor for its section. The host
reports completed holds, including both parts of a corrected input. The
monitor follows the same visual gauge for three proposal durations (bounded
to 30–240 fields). Missing evidence, a changed control combination or a
drop from the observed peak blocks further corrections for that window.

While the gauge rises, the agent keeps its own proposed controls. If a gain
stalls for at least the original pulse duration, a fresh matching suggestion
can receive one follow-up at half the smaller pulse duration, rounded down.
The remainder stays with the original proposal. This never extends the input
deadline. The monitor is transient and resets when transitions are cleared,
including on a fresh replay. It does not update persistent lessons or score
checkpoint success. Practice and speculative branches do not feed it.

### Section-wide timing search

During practice, SectionSearch scores the current route plus the remaining
recorded controls from its source run. The available recording can end
before the objective. Only the supported prefix is editable. Up to four
trials shift the boundary between two consecutive holds in either direction,
preserving their combined duration. The search ranks transitions by the
subsequent integrated gauge deficit and rotates through them across rounds.

A separate reader observes each replay at matching elapsed fields. Only
intervals with both endpoints measured on both branches contribute. The
score integrates their gauge difference in four equal-time quarters and
divides by the reference run's upper-range reading. GainFields is an estimate
in equivalent fields of progress, not elapsed time saved. The gauge must
cover at least 80% overall and 60% of each quarter. The last quarter must
not lose ground, and no quarter can lose more than a quarter of the total gain.

A local ordered image comparison allows modest shifts in arrival times. The
host rechecks the original anchors and handoff motion before storing a prefix.
Without a measurable comparison it can still use the existing shorter-route
experiments. Neither a gauge increase nor an accepted prefix verifies an
objective. Forward execution uses stored inputs and checks the images
without searching or restoring practice branches.

### Alternative section strategies

SectionSearch also evaluates control choices in practice. It transfers
sequences of three to five held sets from visually similar approaches with
better mean gauge readings and stronger gains relative to entry. The original
time slots remain fixed. At most two disjoint replacements are chosen in
different elapsed-time quarters. Practice rounds rotate the first quarter
and vary sequence length.

Each replacement is replayed alone, then together when both exist. A winning
timing change can also be replayed with the replacements. A separate policy
tests maintaining a held set through a recurring brief interruption of the
same kind throughout the editable prefix. The policy rotates among observed
patterns in subsequent rounds. No new button combination is synthesized.

The maximum per search is one baseline, four timing trials and five strategy
trials. The unchanged continuation is included in every comparison. Each
candidate must pass the same coverage, ordered route and cumulative progress
checks. Strategy and ChangedControls in SectionScore identify the experiment
and its changed hold indices. A winning experiment remains subject to host
verification. This is a practice search over saved inputs, not live feedback.

### Feedback during section exploration

SectionSearch.Explore keeps the fixed-input comparisons and adds up to two
private retries. It screens the fixed recordings for the first point where
feedback would change an upcoming hold. When possible, one retry is assigned
to timing edits and one to control changes. Each retry starts from the same
snapshot. SectionSearch.Optimize remains available for fixed-only simulators.

Immediately before latching each hold, the simulator calls SectionPilot.BeforeHold
with the actual candidate array, the slot index and the images and indicators
already sampled on that branch. The pilot compares the most recent three
observations with nearby windows of the baseline. It abstains for ambiguous
direction, low similarity or missing or inconsistent gauge evidence.

The pilot can borrow a neighboring demonstrated control for a displaced slot
or shift time between two future holds. It cannot change elapsed inputs,
the initiating edit, the protected continuation or the total duration.
There are at most six adjustments per retry, separated by at least three new
samples. The fixed candidate remains eligible. The same section scoring and
handoff checks apply to retries. ParentTrial links a retry to its zero-based
fixed trial index and Adjustments records the evidence count and response.
Forward performance replays the selected controls without these private trials.

### Learning from practice adjustments

Each practice section starts with a fixed set of lessons. Before an unknown
intervention, the host snapshots the private branch and compares two short
replays from that state. One preserves the planned pair of holds. The other
applies the proposed adjustment. Both finish with the same following hold.
The comparison uses paired gauge differences halfway through the pair, at
its end and after the common continuation. Each replay has its own visual
reader. Missing readings or substantially divergent final scenes invalidate
the comparison. Up to twelve pairs can be tested in one search.

AdjustmentMemory stores the time-weighted normalized difference, the final
difference and scene separation. A drop in the mean or a substantial late
loss can veto the same adjustment. A sustained gain can move a retry up
the practice queue. One example suffices for identical observations. Transfer
requires two agreeing examples with similar motion, scene, gauge level,
trend, timing offset and control context within the same section. Conflicts
leave the ordinary search in control.

At most 256 distinct observations are kept in the versioned trajectory file.
Lessons are merged only after the search finishes, including evidence from
branches that did not win. The full route still has to pass its own tests.
Local gauge improvements do not verify an objective. Forward play never
branches to collect this evidence.

### Learning through the end of a section

The CopperScreen practice adapter enables AdjustmentSession.SectionWide
when supported by the installed package. The short probe described above
remains available to callers without full continuations. The two types of
evidence have separate control keys. A section-wide key includes a digest
of the planned remaining controls and durations, so an effect learned for
one continuation cannot veto a different continuation.

For a branch with N adjustments the search evaluates the original strategy,
the fully adjusted strategy and N−1 intermediate strategies. Each intermediate
strategy replays the first K adjustments, then all the remaining original
inputs through the same deadline. It is eligible to win the search. With
up to six adjustments on each of two adaptive branches, this adds at most
ten full-section replays. Only the supported part of the winner can be stored
for forward use. No forward search or extra model calls are required.

ComparedWith points to the trial with one fewer adjustment. AdjustmentIndex
identifies the hold where these trials diverge. The learner integrates the
paired gauge difference from that point to the end and separately over the
last third of the remaining interval. It requires a final reading, at least
80 percent paired coverage and 75 percent late coverage. Route loss can
veto an adjustment. A lasting gain requires a nonnegative late effect and a
comparable finishing scene. If both alternatives lost the route, neither
provides a lesson. For these records RemainingFields is positive and Exit
stores the mean late difference. The full route score and image checks
still decide which strategy to retain. The horizon ends with the available
recording, which may be short of the objective.

## Objective progress during section practice

Supply PaceObservation.GoalDistance for a common objective in stable units
with smaller values closer to the goal. The last three samples must improve
on both the initial reference distance and the simultaneous reference
readings. A complete distance trace supports timing search without a gauge.

For visual comparison, supply PaceObservation.View from RouteProgress.Encode
at the same increasing field offsets on both branches. With or without a learned gauge,
the search proposes edits and tests whether they reach distinctive reference
images earlier in order. It checks the median of recent leads and compares
local regions at the expected arrival and actual finish. A higher gauge alone
cannot win or earn positive adjustment credit with this evidence. Missing or
ambiguous samples can prevent promotion. Older integrations supplying neither
signal retain gauge scoring.

This estimates progress along the demonstrated path. It assumes that path
leads toward the objective. Moving backgrounds or timers can mimic progress,
and a different valid route or a changed overlay can fail the finish check.
Verify completion separately. CopperScreen collects visual samples in section
practice when built with the package capability COPPERPLAY_ROUTE_PROGRESS.

### Exploring continuations

FrontierFields records the latest sample with three nearby ordered matches
ahead of the reference or three consecutive improvements in goal distance.
FrontierGain is the smallest advantage in that run of three. Both are search
signals only. A branch can lose its lead and still suggest where to try a
different action.

If visual practice finds no advance, it tries a changed hold at a distinctive
landmark, rotating the starting point by round. Two expansion rounds each
test up to two continuations from the latest sustained advantage, ranking
again after simulation. The trials record ParentTrial and Strategy. Only
observed control sets are recombined. Slot durations and the frozen suffix
stay intact. The section length is fixed, so this explores new paths within
the practice horizon.

A detour can pass the visual comparison if the final segment matches, a
sustained lead reaches the last three samples and the spatial finish checks
pass. With reliable goal distances, divergent scenery is allowed. The host
still decides whether a proposed prefix is safe to store and replay.

### Extending a recorded section

ExtendedSearch.Explore takes an additional field budget and a simulator.
The host invokes it during practice when the fixed-duration search finds no
winner. The maximum extension is half the recorded duration, bounded by the
remaining field budget and available input slots. At least 144 extra fields
and two distinct observed held sets are needed. Samples at and after the
recorded boundary are used for progress comparisons.

The first wave changes a contiguous third of the editable input slots at
three different positions. It leaves protected slots in place and appends
controls from the observed repertoire. A second wave extends the progress
leader and a visually different candidate, testing two continuations each.
Both waves compare against a real equal-duration simulation that continues
holding the last input. A complete search costs up to nine extra simulations.
A first-wave advantage is provisional. The full-length candidate must
sustain a distance advantage or show a visual lead with a comparable finish.

SectionSearchResult.Extension contains the complete experimental plans and
their parent indices. The host checks a selected editable prefix against its
normal handoff and momentum rules before saving. Appended controls stay in
practice. The visual comparison cannot establish completion or infer the
meaning of a terminal animation. A terminated game may have no useful
progress signal beyond its last recorded frame.

### Independent continuation evidence

During extended practice the host forks a private snapshot at the sixth
sample from the end. For the last five intervals it substitutes a different
previously observed held set at each input boundary and supplies synchronized
PaceObservation.AlternateView images. This leaves the main replay untouched.

ContinuationEvidence.Assess learns persistent, changing fields from the
first twelve samples of each branch. It compares normal scene movement
with the visible effect of the intervention. Responsive motion accompanied
by a retained gauge supports Playing. A moving, irregular cumulative counter
can support Advancing. No response, little movement and the loss of a
previously active gauge suggest LikelyFailure. Inconclusive probes yield
Unknown. A gauge can remain visible during a pause, controls can be delayed,
and a cumulative counter can count costs. These states are practice evidence
and cannot certify a win.

ExtendedSearch checks both the intermediate and final horizons. It can
promote continued play over a likely stopped reference, or a stronger
counter trend over the same field on the control branch, at both horizons.
An explicit goal distance takes precedence. ReferenceEvidence reports
both controls. SurvivingReference returns the extended original plan when
it stays active at both horizons. The host still applies the existing
prefix checks and does not automatically play or save an experimental tail.

An unresponsive, moving endpoint with no live indicator may also be
classified as a likely failure if its final encoded view exactly matches
one independently classified failed peer from the same wave. Inferred
labels never propagate. This comparison excludes direct distance scoring.

### Learning a checkpoint continuation

CrossingLearning.Learn examines the surviving reference and extended
branches with a matching active parent. The adapter supplies a fresh replay
from the same practice state for each verification pass. The English bitmap
OCR must show a new whole checkpoint announcement twice within four sample
intervals. Three samples around the original endpoint must be clear before
the event and four consecutive clear samples must follow the announcement.
The host currently samples every ten fields. Identical event timing, all
hold outcomes and the frame digest at confirmation must agree on two passes.

The learned sequence ends at confirmation, splitting the last hold so
the announcement remains visible. In CopperScreen, a verified stretch takes
priority over partial attempts in the same objective scope and prerequisite
route. It remains subject to history, input, field budget and frame checks.
The generic detector does not know the checkpoint number or declare the
user's entire objective complete. Icon-only checkpoints, unsupported
languages and very brief announcements may go undetected.

## Learning short control sequences

SequenceExperiment.Candidates mines adjacent two-to-four-phase windows from
recent observations, at most 120 active fields plus a bounded neutral
settling tail. A sequence is not an entire playthrough. SequenceExperiment.Run
requires the host to evaluate the candidate, neutral input, reverse order,
and each distinct held-control combination alone, from the same private
anchor and over exactly the same elapsed fields. The host supplies a
game-scoped objective metric, signed progress and safety from actual
observations, phase features and a deterministic final digest. Identical
final digests with contradictory grades invalidate the evidence. Neither
camera movement nor score alone establishes a safe landing or goal.

SequenceMemory retains bounded matched evidence per game and metric. Only a
positive margin over every safe control in two training and two distinct
validation starts promotes a sequence. An unsafe or inferior result blocks
promotion; repeated identical anchors are not independent samples. Recall
also requires similar observed context. SequenceExecution checks the
current attempt identity, safety and expected phase observation before
each next action, aborting rather than continuing on reset or drift.

The host owns the branching, outcome evaluation and attempt identity:
CopperPlay does not claim that a universal image-only safety/progress
classifier or live sequence controller has already been validated.

### Automatic visual review (experimental)

SequenceAutomation.NextCandidate selects a bounded unexplored window from
recent guest inputs. SequenceAutomation.LearnAsync captures each matched arm
twice and checks the full anchor identity after capture and after asynchronous
review. It sends a common opening and anonymous before-release/settled
picture pairs to a host-provided observer. Two separately requested reviews
reverse the presentation order and reassign IDs; this checks consistency,
not independent model correctness. The fixed signed ordinal is from -2
(clear major setback) to +2 (explicit local milestone), with unknown
progress or safety as an abstention. Pictures, not model guesses about actions
or pixel-change quantities, are the evidence. The goal and safety criterion
are hashed together into the memory metric so a changed criterion cannot reuse
an old effect. Identical candidate/control picture pairs are a visual tie and
veto the sequence without any model calls. Contradictory duplicate pictures,
unknown, malformed or conflicting reviews never establish progress. The same
inconclusive anchor is not automatically sent again; a distinct anchor can be
tested. Visual-tie and inconclusive records are bounded and persist with the
game-scoped sequence memory.

The host must still supply trustworthy private simulator copies, the goal,
the current attempt identity and a visual observer. The automatic review is
an experiment during paused learning, not a proof of safety between sampled
frames or a real-time policy. Recall and execution remain gated by previously
promoted evidence and per-phase observation checks. No external model
credentials or picture data are stored in the learned memory.

## Objective progress graphs

ProgressGraph stores bounded, scope-specific observations. The caller verifies
milestones and completions against exact snapshots and input traces. Failed or
uncertain edges remain evidence only. Plan searches up to 4096 edge visits,
preferring completion and otherwise deeper verified paths before comparing
the requested reward. Safe minimizes cumulative confirmed risk and ignores
depth. Unknown readings cannot satisfy constraints. The digest detects
corruption and does not authenticate a source. Preflight before execution.

OpeningAnalysis takes at least two 96 by 64 RGB samples. Construct a
StrategySelector per session and pass only legal inputs and observed targets.
Supply a confirmed action once per executed step. Repeated scenes can trigger
temporary recovery. The recommendations are hypotheses, independent of graph
verification and reward.
