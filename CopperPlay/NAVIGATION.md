# Learning navigation

The opt-in navigation modes in CopperScreen and LongplayProbe share LearningRun.
The library has no API, emulator or storage dependency. Its inputs are a compact
description of a raster, audio level, the device menu and observations of its own
actions. An adviser can nominate a recent view as a target or leave it unresolved.
A hypothesis describes a possible aim, prediction and reason to reconsider. The
local learner currently tests similarity to the proposed example. It does not
interpret arbitrary sentences as reward functions.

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
examples. Promotion requires improving on held-out examples without worsening
prior check error. Validation tests prediction accuracy. It cannot certify
navigation or guarantee retention. Use a separate directory for an independent
experiment. Each new grant has a local ledger in CopperScreen user data, and
copies carrying the same experiment identity must match its revision.

## Stopping and resuming

Live navigation estimates input from the serialized request length, counting
one token per byte including encoded pictures plus 2,048 tokens for framing.
The estimate caps at 272,000 input tokens and falls back to this cap for
unknown lengths. It reserves all 1,800 output tokens and protects a further
USD 0.20 for review. Navigation counts requests for reporting only. A request that does not fit pauses before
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