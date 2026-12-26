# Learning from route encounters

EncounterTracker detects relative approach between visible components after a
reversible visual gauge has been identified. Candidate pairs use track motion,
relative position, size, gauge level and change, and a sampled colour grid
around the projected meeting point. A pair of components may belong to one
sprite. Overlapping image bounds are only a hypothesis about interaction.

VisualMemory.Groups keeps a separate identity for components that move or
animate together. Two supporting transitions are required. Each member must
agree with every other member, and drift is bounded relative to the original
layout. Groups can retain missing members for two observations. Links and
groups survive serialization. Group IDs refer to the founding track within
one visual history. A part with ID zero is an unassigned raw detection.

A previous single component can also split into two nearby same-colour
pieces. SplitFrom carries the parent's reference geometry at the estimated
centre of the pieces. One compatible decomposition is provisional. Two
consistent observations allow control previews to use the combined motion.
For intact groups, previews report a shared displacement once when both
branches retain the same members and agree on the displacement difference.
Dense attribution binds complete groups at the last identical observation
on all four paths, or at the saved origin if they diverge immediately.
Every member must already qualify as a foreground identity. Later groups
and split hypotheses with unassigned pieces cannot establish shared identity.
Earlier captures without groups retain component-only evaluation unless
retracked from detections.

A bound group contributes one camera vote and one candidate identity.
Each interval sweeps every measured part against each part of the other
object. A contact needs one such pair. The bypass needs clearance for every
pair through onset. A missing member blocks a positive decision for that
interval. A visible member can still veto recovery by coming too close.
The repeated contrast may touch another part of the same group. ObjectCause.Group
retains both member lists and the closest pair at each contact. The older
nested-animation check remains available for ungrouped candidates.

When an anchored group dissolves, the original IDs can still exclude
contact. Both routes must retain every measurement through onset. For
each pair of parts and each sampling interval, at least one axis must
keep the same ordering and clearance margin at both ends. A possible
split widens the measured member to enclose all its pieces. A missing
ID, a crossing or ambiguous clearance leaves the regular gap checks in
charge. This fallback can only exclude contact. It cannot establish
a hit, a clear bypass for a hit, or a new identity.

ClearedByMembers counts these exclusions, including any that regular
gap recovery would also have cleared. GroupedPairs and GroupedLostTrack
count comparisons involving one or two groups. Grouping changes the eligible population, so compare loss rates with
their denominators and inspect group coverage separately.

In practice the emulator adapter compares a proposed hold with a previously
observed control for the same duration, then releases both for the same
recovery interval. The adapter reuses those two paths across candidate pairs.
EncounterProbe requires the tracks to remain visible through the comparison
of proximity. It rejects simultaneous approach on both paths, subsequent
visible overlap on the putative bypass, incomplete gauge readings and
dissimilar final scenes. It estimates near passes between adjacent observations
by sweeping relative track positions in units of their combined half-extents.
Missing identities and large track jumps cannot establish such a pass.
Simultaneous candidates prevent attribution to any one pair.

RouteEffect records signed differences for proximity versus separation at
the end of the input, after recovery and over the full elapsed window.
EncounterMemory retains up to 64 object lessons and 64 place lessons. A clear mean advantage must
survive the late check. Transfer requires agreement from distinct sources
with matching controls, duration, section, object colours and similar
motion and surroundings. A single example applies only to its exact source
and context. Forward play consults memory without creating branches.

## Local consequences

EncounterLandmarks adapts the offline PlaceProbe prototype. It describes the
last six observations as spatial colour tiles. A bounded monotone alignment
allows dwell and skip while requiring a close final view. The forward match
must beat reverse traversal by more than one mean colour unit. Static or flat
histories are insufficient. The episode scope, incoming pace, change in pace,
hold duration and tested controls must match. Nearby conflicting alternatives
suppress the suggestion. Place matching alone can only suggest a fresh
practice experiment, including when a previously seen object is occluded.

PlaceEffect records a difference between two routes even if component
identities are lost. It requires complete measurements, comparable final
scenes, a time-weighted advantage of at least 0.025 of gauge extent, and
two consecutive differences in the same direction including recovery.
A late reversal vetoes the preference. The measured result can inform the
current practice action. Forward execution never follows a place match alone.

## Visual identity

VisualMemory keeps 32 foreground tracks and a separate reserve of up to
32 established tracks. A visible observation updates the centre, velocity,
colour history, occupied area and a 4 by 4 sample of the component. A new
colour or a large scale change requires agreement in predicted position,
shape and proportions. Previously seen colours can recur during animation.
A large width does not grant equal freedom to move across a narrow height.
Competing matches with similar costs leave the identity unresolved.

A track with at least four observations can survive six missed samples.
Younger tracks expire after two. The reserve is saved with the visual
memory. Missing positions account for camera displacement and do not
count as observations. The first and previous colours are optional so
older checkpoints remain readable.

When an established component joins a larger region of the same colour,
VisualMemory checks for a narrow connection to the surrounding pixels.
It scans full runs in both orientations around the stationary and moving
estimates. Each retained run must connect to the next. The measured ends,
area and mask must fit the last observation. A solid surface, a broad
attachment or competing owners cannot justify a cut. This check is for
compact silhouettes with a visible boundary. It cannot infer an invisible
object from its predicted location. For replay, up to 16 detached candidates
are stored separately after the ordinary and recovery-only detections.
They can only restore an existing identity. They cannot start another one.

An abrupt extension or contraction along one axis can preserve identity
when the other dimension, position, visible mask and fill agree. Competing
regions in the old or new footprint block this exception. A wider split
can be recognized when both pieces still match the old outer edges and
span. The two pieces remain separate measurements for contact checks.

During dense comparisons, additional measurements can continue an
established identity. A visible reserve observation can supply the same
ID. Dense pixel capture keeps the original 192 largest eligible regions
and a separate list of up to 32 smaller, thinner or larger regions. These
RecoveryOnly segments must cover at least eight pixels. One-pixel-wide
or one-pixel-high strips only fill spare slots in this list. Up to 16
additional regions from either overflow list can be retained as recovery
evidence based on colour, area and proximity to established tracks.
All recovery regions must fit within half the display on each axis (measured
by coordinate span), and avoid indicator bounds. They are excluded from
foreground association, group discovery and anchor selection. Ordinary
observations retain the original segmentation thresholds. Old detection
captures lack the extra pixels and need a new replay to benefit.

When an established thin component crosses a segmentation threshold,
the match compares length, thickness, fill and mask separately. Motion
must align across the short axis and match the centre or a corresponding
end along the long axis. Ambiguous regions cannot supply a new identity.

The second pass checks all retained detections, including unassigned
components in the first 64. It requires compatible
colour, shape, size and motion, a unique match in both directions and
another observed continuation. All ranks compete before confirmation.
Within the first 64, an established track needs either an exact stationary
repeat or a compatible return of the original identity at the next sample.
The return constrains position and dimensions using the elapsed intervals.
Every recovered position comes from a detection. A single-frame change in
thickness between matching dimensions can veto a parallel strip. A missing
prediction cannot start or confirm a match. The foreground identities,
anchor, initial eligibility and gauge samples stay fixed. A later
confirmation can arrive after the gauge first changes, but only the
measured components through onset are tested for contact.

A motion pass can extend a track with three consecutive visible
observations when the earlier passes stop. If the last two observations
repeat, it estimates motion from the preceding change. The estimate
only scores actual detections. Width, height, shape, colour and occupied
area constrain each match. Both directions must have a unique winner.
Nearby lookalikes can veto a match even outside the predicted motion.
Assigned regions and detached fragments cannot supply a continuation.

A continuation needs an uninterrupted sequence with at least two
distinct measured positions. An incompatible immediate return of the
original ID rejects the sequence. Accepted regions are appended to
Additional and leave foreground tracks unchanged. Recovery requires
raw detections from a dense capture or DetectionReplay. When the evidence
runs out, the remaining interval stays unmeasured.

Short occlusions receive a separate check after motion recovery. It uses
two original observations before and after a gap of up to four samples.
The returning ID must already be established on both sides. A raw component
inside the gap must match both appearances, fall near the time-weighted
path and agree with local motion on each axis from at least one end.
The same measurement must win by a margin against both nearby detections
and competing tracks. Detached and assigned components can block a match
but cannot supply one.

For thin components, a parallel strip can match the incoming motion and
still disagree with the returning track. Cross-axis displacement, thickness
and nearby alternatives can veto tentative continuations in longer gaps.
A unique fixed silhouette that matches all four anchor observations can
survive a differently shaped neighbour passing it.
This check leaves original foreground and reserve measurements intact.
A newly recovered measurement following a blind interval starts with zero
velocity. No intervening positions are generated, and the normal gap checks
still apply to contact and clearance.

Foreground size filtering can leave a distant same-colour fragment as
the only ordinary candidate when a long strip grows. A sharp contraction
must overlap either the predicted or the camera-adjusted stationary span
on the long axis. This prevents a disjoint fragment from claiming the
identity before dense recovery can inspect the larger segment.
In a full foreground list, an object near the area cutoff can also
lose its place to a larger component. When both silhouette and size
change substantially, the match must overlap the predicted or paused
footprint on each axis.

For a moving object absent for 7 to 24 samples, dense analysis can
recover an unassigned run after its last measurement. Three consecutive
original observations establish a velocity in display coordinates per
field. At least three consecutive raw detections must agree in shape,
colour, direction and timing. Nearby alternatives, already assigned
components and overlapping claims block recovery. The first pass uses uniform
motion with at most two pixels of displacement error per axis. If it
fails, a second pass fits motion along the incoming direction using
field times and the measured positions in this encounter. It reserves
at least one observation for validation. No fit is shared between objects
or saved as a game-specific rule.

The quadratic model estimates acceleration or deceleration while
preserving the measured incoming displacement. For perspective, a
linear fit of inverse apparent size predicts the change in scale and
position together. A longer run can support a new speed following an
initially accurate arrival. The first four returning observations
estimate the slope and intercept. The next two must match the prediction.
A later departure ends the run at the last supported sample, without
refitting past the departure. The fitted path must explain all retained
points within 1.5 pixels per axis. These models cannot follow a turn,
claim an assigned detection or supply a measurement inside the gap.

Test gaps made by removing a known track and leaving its return
unassigned bypass the foreground ownership check. Measure those cases
separately from natural losses, which may have no visible return or
may already have another active owner. The first returning observation starts
with zero velocity and the entire blind interval stays empty.

LostTrack is a count of pairs. One missing region can interrupt many
comparisons. GapExpired counts gaps exceeding 24 samples or still open
after six missed samples at the first gauge split. MissingAtOnset
counts a shorter unresolved gap at the first gauge split, and
PossibleContactDuringGap and UnsafeReturn count unsafe comparisons.
These four disjoint reasons sum to LostTrack. ReacquiredPairs can overlap
the final outcomes.

A comparison can resume after a gap only with fresh measurements on
both paths and renewed separation on the same axis. The first returning
observation cannot establish a contact. After 7 to 24 missed samples,
both paths must show two consecutive separated observations before a
new approach can count. The comparison retains its original identities
without extending the individual track lifetime or filling in missing
positions. Losing a track on the bypass
after a suspected contact disqualifies the comparison unless raw evidence
supports the terminal clearance check described below. ReacquiredPairs
counts resumed pairs, which can later end in any of the reported outcomes.

## Object attribution

For a measured place effect, practice can replay both inputs at finer
intervals and repeat the comparison with the same exposure to each input
in opposite order. Branches start from one snapshot and share observation
deadlines. Each comparison has a matched release period. If reordered half
inputs never separate the gauge by 0.025 of its extent, or yield only a
one-directional pulse with time-weighted magnitude below 0.015, two
full-duration sequences are compared within the same horizon. A measurable
opposing pulse in the retained short observations vetoes attribution.
A repeat contact must occur after the input order changes.
Missing gauges or divergent endpoints cannot trigger this retry.

### Targeted counterfactuals

When a route-specific contact remains unresolved, Experiment can request
four further practice rollouts. It selects a pair seen in both comparisons
when available, then prefers an early encounter with room for two distinct
input windows. These rollouts use only the two existing controls. The
approach follows the contact route up to each window, then exchanges two
equal pulses ending at the observed contact field. Both orders release
together. Window widths differ between comparisons. The callback must
restore the same snapshot on every invocation, even after cancellation.

AttributionTrial.FollowUp saves the hypothesis, plans and measurements.
For a supported timing effect with no isolated candidate, the planner
can request up to two additional rounds of four paths each. It prefers a
measured bypass over a partial separation and ranks response strengths
within those categories. The first refinement changes the shared approach
and pulse duration based on observed contact, track loss and response.
The second introduces a common neutral interval before compensation.
Within each comparison, both paths retain the same control exposure
and total duration. This stage uses at most 18 paths including the initial holds,
short orders and optional longer orders.

Each refinement must independently pass the same two-window attribution
checks. The planner never combines wins from separate rounds. A partial
separation guides exploration only. A bypass through the original onset
requires a measured minimum gap of at least 1.25 with no missing field.
An absolute mean gain of 0.015 is the minimum sustained response size.
The outcome and contact checks can still reject such a comparison.

DetectionReplay expects the initial four targeted paths after the
existing four or six, then four more for each FollowUp.Refinements entry.
Saved plans are checked against the schedule derived from the previous
measurements. Older trials without these arrays still use their original
path count. ExperimentResult.Refinements holds the results in order,
while ExperimentResult itself reports the initial targeted round.
AttributionResult.Cause and Reason give the overall decision.
AttributionResult.ExperimentResult records the decision and both sets of
contact diagnostics. NarrowGain and WideGain compare the mean gauge values
in plan order. Observations follow plan order and describe the pair up to
the original effect onset, even when the new gauge response is weak.
An empty array means no common pair could be measured or the trial was
invalid. A zero field means that event was not observed. Always check
FirstMissingField before interpreting a zero FirstTouchField.
Inspect Unresolved for the contact field, the first
blocked observation and the reason a comparison failed.

### Paired intervention search

When a measured bypass lacks a matching touch, CopperPlay freezes its
original plan and observations. It tests up to four new contact paths
for each of two distinct input exposures. This stage brings the total
to at most 26 paths. Each new schedule preserves the total duration of each
control and neutral time. The planner front-loads the input associated
with contact, moves the neutral interval or splits an input pulse.
Schedules with identical field-by-field controls are deduplicated.

FollowUp.Probes stores only the new paths. Bypass is a zero-based index
into the four initial targeted paths followed by the refinement paths in
execution order. DetectionReplay appends one detection sequence per probe.
Assessment regenerates the designs and rechecks the referenced clearance.
ExperimentResult.Pairs reports measurements and decisions for each probe.
Confirmation contains the final two-window comparison when available.

The first isolated match per bypass can enter confirmation. The same
bypass cannot replicate itself. Opposing isolated effects veto promotion.
A raw overlap, a strong gauge response or missing observations alone
cannot identify the responsible object.

Promotion requires a supported original timing effect, matching identities
and two isolated responses consistent with the original contact direction.
A later arrival must be established during the history common to the
original and targeted branches. A copied trajectory, a divergent shared
approach, an inconsistent final scene or a fading response cannot confirm
a cause. When supported, Cause describes the two targeted comparisons.
Original and Reordered still describe the initial experiment.

### Isolating simultaneous interactions

When paired probes show independent motion or linked components with
another unresolved contact, the planner tests up to four more schedules
for each of two exposures. It advances short portions of a different hold
or release to the start of a measured contact route. Control durations,
neutral duration and sample deadlines stay fixed. The complete experiment
uses at most 34 paths. FollowUp.Isolation stores the extra paths in replay
order after FollowUp.Probes. Older captures can still compare existing arms.

ExperimentResult.Comparisons compares distinct schedules within each
exposure. Arm zero is the bypass, arm one its original partner, followed
by that bypass's paired probes and isolation paths. These comparisons
reuse observations and cannot serve as independent repetitions. Interactions
reports object IDs, touch times, first missing fields and minimum gaps.
An unbound object has no measurements. A late competitor needs two
unique successive observations before the encounter, consistent across
the original and compared paths, with matching local IDs. The earlier
body is measured again on each path when its peer arrives.

A comparison must change one interaction. Linked parts may change together.
Other known contacts must stay clear on both paths or maintain identical
near-contact geometry and timing through the response. A lost competitor,
an additional plausible cause or conflicting evidence blocks attribution.
Confirmation uses the first qualifying contrast in each of two distinct
exposures and applies the usual timing, identity, scene and persistence
checks. A single contrast can guide investigation but cannot establish a cause.

### Timing evidence

A place lesson can retain a timing result when no object can be isolated.
The signed differences compare the first hold with the second and the
first-then-second sequence with its reverse. Both orders use identical
amounts of each input. A longer test uses the same observation horizon
but a shorter release period, so the comparison measures the tested
sequences and cannot identify an optimal hold length.

For a supported order effect the sustained single-hold and sequence
differences must agree in sign. The first two material readings must occur
after both sequences switch. The time-weighted difference from the first
observation at or after the later switch and the final difference must
both retain at least 0.015 of the gauge extent. Weak, reversed, conflicting
and faded results stay visible in the evidence. A supported comparison
can break a tie when proposing a new practice experiment in a matching
location. Conflicting supported alternatives still yield no suggestion.
Timing alone cannot identify an object or authorize a forward action.
Compatible older place records can acquire timing evidence on retest.

### Visual contact checks

Dense observations rescale motion predictions to the new field interval.
Anchor tracks at the end of the exact common track and gauge history.
Later arrivals need two consecutive unique matches in colour, dimensions,
area and position across all four paths. Local IDs can differ. The first
path supplies the reference IDs. Median displacement of shared tracks
estimates camera translation when a majority agrees. The more
input-sensitive member of a pair is the responder.

When there is no majority translation, the evaluator checks the camera
shifts of independent landmarks over three consecutive observations.
A majority of the other measured bodies must have stable shifts, with
at least three spatially separated landmarks. Every stable translation
must identify the same responder with the usual displacement and ratio
margins. ResponseAcrossLayers counts these decisions. Multiple plausible
targets retain their original ordering for isolation experiments.

### Simultaneous contacts

For two same-field contacts on the same route with one shared participant,
ContrastDiagnostics.Structure and PairAssessment.Structure report the
component IDs, observations, appearance transitions and distinct relative
offsets. The raw candidates stay available. Larger sets still use the
existing group and compound checks.

* SharedObject requires a nested pair, a one-to-one relationship between
  appearance states, coupled changes before contact and differing animation
  timing across paths. Each arm must show at least two transitions through
  effect onset. Scrolling and repeated identical frames provide no support.
* SeparateMotion requires prior separation on both routes and at least two
  distinct configurations with materially different relative displacement.
  This distinguishes visual motion without claiming two independent causes.
* Unresolved preserves uncertainty when evidence is incomplete or conflicting.

A linked pair may enter paired confirmation. Promotion still requires two
independent comparisons with consistent component identities, appearance
states, roles and effect direction. The enclosing component and inset are
retained together. A simultaneous alternative with an unclear responder or
missing bypass prevents a unique attribution.

### Same-colour neighbours in comparison paths

When a component splits or rejoins, its centre can move toward a neighbouring
component. Dense comparisons keep one frame of detections before assignment
so the tracker can recognize a neighbour even if it had no track ID. If an
established track would jump across its short axis onto that wider neighbour,
the tracker checks for a continuation with aligned edges, overlapping span
and similar pixel density. The replacement must still win uniquely in both
directions. An ambiguous match leaves a gap.

This history belongs to one path and is rebuilt by detection replay. A
corrected track can invalidate the original contact hypothesis. In that case
the old follow-up plans cannot confirm a cause. Re-evaluate the original
comparison before using any recorded intervention.

### Clearance across longer gaps

The comparison tracker can lose an ID while the raw components remain
visible. CopperPlay checks each intervening sample for separation. A compact
component needs a unique sequence of compatible, unassigned detections and
two fresh measurements of the original track on return.

A narrow region may break into pieces. When each piece stays within the
same row or column band, only separation across that band is usable. The
pieces must maintain overlapping coverage between samples with consistent
pixel density. A returning track or two distinct, nearly full measurements
after onset must confirm the band. Crossing sides, losing both objects,
missing a required sample or finding conflicting ownership stops the check.
These measurements cannot establish contact or supply a motion estimate.

ClearedAcrossGap counts pairs excluded on both routes through onset.
ExtendedClearance includes bypasses verified using these checks. These
results need the raw detections restored by DetectionReplay.Reobserve.
An observation without that evidence remains unresolved.

### Delayed clearance

A new intervention can change the effect onset. The original bypass
measurement still covers only its original interval. The paired comparison
checks every subsequent measurement through its own onset. If just one
ungrouped track disappears at that final measurement after a clear interval,
CopperPlay can use the raw detections for exclusion only. An established
track must return within three further samples alongside the other body.
A compatible, unassigned detection must be present at onset. All nearby
same-colour alternatives, including assigned fragments, must stay clear
relative to the preceding and returning measurements. This check creates
no track and cannot establish contact. Without raw detections the check
fails closed. Use DetectionReplay.Reobserve to restore that evidence.

ExtendedClearance counts pairwise exclusions at onset. These counts and
ResponseAcrossLayers cover all pairs in the contrast. PairAssessment
retains the original clearance, the new onset and the candidate list to
distinguish competing contacts from lost evidence.

Each comparison must isolate one new contact by the first sustained gauge
difference. The other route must remain clear through onset. Both comparisons
must implicate the same pair in the same roles with the same sign of effect.
A single object can contain multiple tracked colours. When both comparisons
implicate the same components simultaneously against one common counterpart,
the learner checks whether the enclosing region and each inset change
appearance together before contact. They must stay nested on all four
paths, with a one-to-one mapping between appearance states and evidence
of transitions at different times across comparisons. Simple overlap,
movement with the camera or duplicated responses cannot resolve ambiguity.
Original and Reordered retain the raw contact candidates. The enclosing
track represents the group and Cause.Components retains its other members.

PlaceEffect.Cause records the reference tracks, contact and onset fields, and
contact-relative mean differences. IDs are local to the fork. An unresolved
cause leaves the place lesson available for future experiments.

This is conditional evidence. Bounding boxes can touch without a physical
collision, the camera can follow the controlled object, and changing input
order can itself change a gauge. A gauge may not reflect objective progress.
No object receives a universal reward or penalty.
