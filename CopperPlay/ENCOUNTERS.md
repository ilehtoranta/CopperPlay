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

If the timing effect is supported but ordinary screening produces no
candidate or primary blocked contact, CopperPlay also looks for repeated
differences in visible contact. Examples include a measured approach when
the other route loses sight of a component, and one route leaving a
shared overlap while the other remains in contact. The same identities
and contact side must recur in both comparisons before the gauge response
or at its onset. A gap on the approach side resets its history. A new
measured separation is necessary to infer a subsequent approach.

ExploratoryContacts records these leads separately from confirmed contacts
and ordinary blocked contacts. They only authorize practice. The planner
prefers a new approach over a difference in release timing. It starts the
two input orders immediately, varies their durations and inserts a neutral
field if a schedule would otherwise duplicate an earlier order. A cause
still needs two measured contrasts meeting the ordinary attribution checks.
An unobserved alternative is never counted as a bypass.

AttributionTrial.FollowUp saves the hypothesis, plans and measurements.
Each four-path result includes StartingGap for the selected pair. If the
last shared observation is already close, CopperPlay walks back along the
common history to the nearest measured clearance. A missing identity or
changed group stops the search. Approach records the old field and gap
and the selected start field. A touch in this shared approach counts on
both paths and cannot establish a bypass. NarrowGeometry and WideGeometry distinguish an
already close pair, lost measurements, shared touches, and observed
clearance. These describe the pilot or refinement, independently of
outcome strength and any subsequent confirmation.

For an unresolved, supported timing contrast with a close pilot anchor,
EarlierDuration can request one further practice experiment from the
preceding hold. The host keeps one private snapshot with its original
visual history and gauge, invalidated on a tracking reset. It requires the
same section and measurement, a distinct source and enough remaining
fields. Both inputs start earlier with equal, bounded holds. The host
samples the approach at two-field intervals plus the usual deadlines,
even when the new response is weak. Only a fresh sustained contrast
qualifies for independent attribution tests and storage at that earlier
source. The retry never changes the current decision or runs recursively.
Performance uses no snapshot or rewind.

### Relative motion and component animation

AttributionResult.Motions describes each nominated pair of single tracks.
This compares the participants of a single apparent encounter. The separate
ContactStructure check compares two simultaneous contacts with a common
participant. Neither check treats colour or a shared screen translation as
proof that two parts belong together.

The tracker uses the common approach and four intervention paths. SharedObject
requires a repeatable mapping between both appearances and their relative
offset, synchronous shape changes and a return to the original pose at
different timings on at least two paths. The old extents must stay apart
when the new bounding boxes meet. An incomplete history cannot establish
a reversible animation. Such pairs are excluded from attribution, targeted
probes and bypass learning. Historical captures retain their raw measurements.

SeparateMotion describes relative travel that closes a gap even with the
original extents. Stable silhouettes can show it directly. With changing
outlines, two distinct approaches must each show at least four progressive
closing steps, enough displacement and overlap within both the old and
current extents. A later loss does not erase a measured approach. It still
prevents inferring clearance during the gap. Separate motion never proves
causation, and ambiguous evidence remains Unresolved.

There is also a separate test for relative travel before overlap.
Divergence compares the two holds and the two orderings separately.
It uses only the uninterrupted prefix where both paths show the pair
clearly separated. Either participant may serve as a reference if its
outline stays stable in each path. The test subtracts camera translation
using relative coordinates, then discounts differences in the other
participant's size. Three growing differences, movement on both paths
and a minimum displacement are required. Duplicate poses add no votes.
A later gap cannot erase this evidence or extend its verified interval.

FirstMissingFields and FirstOverlapFields report the earliest observed
events on each path through its first loss. Zero means no such event,
and minus one indicates the origin. ClearPrefixSamples is the largest
shared clear prefix of either comparison, including repeated frames.
PeakDivergenceAdvances counts increasing differences in a stable interval.
SustainedClosures counts paths meeting the original closure test.
Relative travel breaks ties between equally replicated hypotheses in
practice. It cannot satisfy a contact, clearance or causal test.

### Retesting a moving pair

When both pilot comparisons lose the alternative or both arms touch,
Retry records the focal IDs, divergence interval endpoint, predicted
contact, original response onset, geometry failure counts and timing
outcome. Only the exact pair with sustained pre-contact divergence can
request this retry. A reversed ordering can motivate another measurement
but cannot confirm an effect. A verified cause or bypass stops the retry.

The practice host can start one hold earlier. Both new holds end at the
last measured divergence, subject to the normal duration bounds. The
window must end before predicted contact and include observation time
beyond the original response onset. The earlier fork independently
discovers its objects, measures the route effect and runs the existing
attribution checks. No ID or causal evidence crosses the fork.

If the usual camera estimates disagree, a moving background can still
identify the responder when every plausible measured translation agrees.
At each of three consecutive samples, the fallback bounds both axes by
all available non-participants' displacements plus one pixel. It requires
five bystanders per sample and three spatially separated landmarks
continuously measured in both arms. Even the nearest possible distance
for the stronger responder must be at least two pixels and twice the
other's maximum distance. All three samples must agree. The
BoundedCameraResponses diagnostic counts successful bounds. Contact,
clearance, delayed response and replication still have independent tests.

### Responses before the projected contact

A contact time projected from the original trial is a reference, never
a measurement on the earlier branch. StudyTiming checks for two consecutive
gauge differences in the direction of the earlier route gain, both strictly
before that reference. It runs only for motion retries. It does not carry
object identities, observed contact or causal labels across snapshots.

The recorded input is replayed to the original decision boundary, followed
by each original hold. Gauge values and encoded scenes must match the two
original paths at every original sample through the response confirmation.
Missing timing measurements or a failed replay prevent storing the retry.
The current input decision and original evidence stay unchanged.

The two earlier holds supply AA and BB. Two crossover paths AB and BA
switch at the original decision boundary. PrefixA and PrefixB compare
the early choices under each fixed later choice. SuffixA and SuffixB
compare later choices under each fixed early choice. OriginalDuration
replays the diagonal paths with their original release time relative to
the decision boundary. Identical control schedules share rollouts. At most
six additional private paths are measured. No additional inference is used.

A timing explanation requires consistent contrasts on both onset samples.
A changed response under restored release timing takes priority. An early
or later input explanation requires both corresponding contrasts to persist
with the other contrasts below threshold. Mixed evidence remains conditional.
The compact results belong only to the earlier source in practice memory.
They describe control dependence and cannot identify the physical mechanism.

### Matched bypass search

ExploreBypasses runs after the main trial, including on an earlier retry.
It can use a single contact that failed to replicate in the reordered
comparison, or a pair with a measured approach that touched on both holds
and all four pilot paths. It preserves one contact hold and varies the
timing of exactly the same active and neutral fields on up to four paths.
A delayed hold tests whether an apparent bypass only defers contact.
Spaced shorter pulses can prevent that late contact. The trial records
these paths in Bypasses, after any isolation probes in the detection log.

Assessment reconstructs the allowed plans, checks the common history and
final scene, and tests every component for uninterrupted separation from
the shared anchor through the original response onset. A split or large
jump cannot establish clearance by skipping across the other object.
ThroughField distinguishes the verified interval from later observations.
Only FullRecovery certifies clearance through the final sample. A source
can remember the successful schedule for a matching practice trial.
It is tried first and verified again. No object ID is transferred between
experiments. Neither visual separation nor its measured gain is independent
confirmation of the effect's cause, and neither authorizes a performance
input.

### Independent verification of avoidance

AttributionResult.Avoidance reports a geometric result. A single isolated
contact on a simple hold must have a measured clear alternative on the other
hold. CopperPlay checks the same anchored pair through the original response
onset on a second clear path, using a reordered control sequence or a
validated matched bypass. ContactPath identifies the original hold.
ReorderedPath or BypassAttempt identifies the independent observation.
ThroughField bounds the claim even when the path continues for longer.

The validating controls must differ from both original holds before contact.
Samples during identical inputs must agree. The two clear approaches must
show different relative positions of the roots by at least two pixels on
one axis before contact. Camera motion, a changed silhouette, a copied
approach or a later change of direction cannot satisfy this check. A
positive result cannot supply a missing response, promote a cause or
authorize a control.

### Avoidance of a visible region

A coloured part of the scene may split or join other parts as the view
changes. AttributionResult.RegionAvoidances tests a different question.
Did the same tracked body touch pixels of a given colour on one hold and
stay clear on two distinct approaches? The region includes every pixel of
that colour, even when the pixels are disconnected. It has no object ID.

ObserveWithDetections measures up to 64 ordinary components. For each
connected component it counts shared horizontal and vertical pixel edges
and records the nearest pixel of each other colour within 32 pixels
(Chebyshev distance). These measurements stay in the raw detections.
Reobserve restores them for comparison. Missing measurements, ambiguous
components and patches with more than 64 other colours cannot certify a
gap. Older captures without these measurements still support pair analysis.

The subject and all its parts must remain visible from a common anchor.
After a closing approach, at least three edges must touch on each of two
consecutive samples. The other hold and a reordered input must each stay
at least three pixels clear at every sample through the final observation.
Their controls and measured approaches must diverge before contact.
FromField and ThroughField delimit the sampled interval. Unsampled fields
are unknown.

This visual check spans the trial even when a measured response starts
before the touch. A result cannot establish an object pair, a physical
collision, a gameplay benefit or the cause of the response. It does not
change control selection or learned effects.

### Testing for a penalty after contact

ObjectAttribution.Assess includes Penalties for a visible region, a pair
with a verified reordered avoidance, or an isolated pair attributed in
the initial two comparisons. A targeted follow-up uses different paths
and cannot be assigned to the original controls.

Each LossWindow compares one contact path with a clear path. FirstDifference
marks the first material gap in either direction. A gap at or before the
touch cannot demonstrate a later penalty. NewLossField measures a separate
decline after the touch. The contact path must lose at least 0.025 of the
normalized range and fall that much more than the alternative, relative
to the gap at contact. Both conditions must persist for at least four
fields through the end of the observation window. AdditionalLoss reports
the smallest sustained excess loss, capped by the absolute decline. Zero
means the test found no such sustained loss. Check Complete and ThroughField
before interpreting that result. A sampled screen alone cannot verify a
gameplay penalty.

In private practice, StudyPenalties requests four rollouts from the same
source if a comparison qualifies. The host must restore the fork for each
call, apply the supplied plan and return one PenaltyTrace reading per
requested field. The study extends neutral time if necessary to observe
twelve fields after contact. It checks every original gauge sample and
requires identical readings while inputs match. Invalid observations
raise InvalidDataException. The extra readings measure outcomes only.
They cannot extend an interval of verified visual clearance.

An observer may supply an independently established objective name and
normalized progress series in Outcome, oriented so higher is better.
Leave both absent when the meaning or direction is unknown. A rescaled
copy of the gauge is ineligible. ReplicatedPaceLoss requires an isolated
pair, two differently timed touches during release, continuous clearance
on the alternatives through the outcome windows, and losses whose onset
shifts with contact to within one field. SupportedPenalty also requires
that timing test on the independent objective. Two avoidance paths sharing
one contact can reject an explanation but cannot replicate it. These
results are local to the comparison. They never assign a reward to a
colour, alter the controller, or prove an internal collision mechanism.

### Isolating a loss after release

Assess reports InputLoss when two equal-duration holds differ by one
control, then one gauge drops after release. The fall must persist for
at least four fields relative to both the preceding reading and the
other path. This screen uses the initial holds even if a later visual
encounter could not be isolated. It describes a practice contrast.

StudyInputLoss investigates that contrast from a private fork. The
callback restores the same source on each invocation, executes the
supplied plan and adds one normalized pace reading per field to a new
InputLossProbe. Stereo samples and an independent normalized objective
are optional. The observer supplies the objective identity and orients
progress so higher is better. The probe retains no pixels or PCM.

The study reproduces both releases, crosses both prefixes with the
shared controls together, individually and with each omitted, then
tests a single control whose presence consistently prevents the loss.
It moves a pulse of the original duration one field at a time. Every
timing has an alternative with the other prefix and the same pulse.
There must be at least two consecutive successful starts and two failed
starts, with no reversal. LastSuccessfulStart and FirstFailedStart are
one-based fields relative to this fork. The tested range ends before
the initial loss, with at most twelve delays and four shared controls.
Equivalent schedules share an observation. Mixed effects, a falling
control path or too little time to test return no study.

AudioOnset is the start of a two-field increase in high-frequency energy
relative to the preceding five fields. AudioRecognized marks when both
fields are available. A cue must precede the loss on every failing path
and be absent on all controls. It can corroborate an interaction without
establishing its physical cause. SupportedObjective requires a separate
sustained decline that follows the same intervention pattern. A duplicate
or rescaled gauge cannot qualify.

Pass the recorded held inputs **after** the initial hold as continuation
to test what occurred in play. Both prefixes receive that same sequence,
clipped to the observation horizon. Omitted continuation means untested.
Continuation.Reproduced is true for the same decline, false for a stable
comparison and null for ambiguous evidence. Neither a timing boundary nor
an audio cue authorizes a performance input or modifies policy memory.

### Comparing possible physical causes

ObjectAttribution.StudyImpact is an optional offline extension of
StudyInputLoss. Restore the same source in the callback for every
plan. Supply one ImpactProbe.Add per requested field with normalized
pace, the complete composited image in the origin's coordinate system,
its width, and optionally stereo samples and independent progress.
Buffers may be reused immediately. Frame size, image, audio and
measurements must agree throughout identical input prefixes. The
study retains fingerprints and component measurements during the
experiment. The result contains no images, audio or fingerprints.

The study reuses the control timing trials and can also shift the
distinguishing input on the losing path at its original and double
duration. It runs at most 70 distinct plans including an optional
recorded continuation. Each contrast compares adjacent pulse starts
at equal duration, with at least two trials on either side of one
consistent outcome transition. Fields are one-based. Zero means no
observed difference or touch. Missing audio evidence is null.

VisualCounterexample means the two outcomes shared the entire image
history through the onset of a sound characteristic of the loss.
The sound can be recognized only on the following field. Hidden
state and display latency can mask a real collision.

Passages lists continuously observed, similarly sized components
approaching a stable reference selected from the origin. A gap is
the minimum box separation through the loss field. Only adjacent
pixels belonging to the actual connected components count as touch.
RepeatedTouchAssociation requires a single matching candidate, a
shared approach, touch before the sound only on losing paths and
clearance on alternatives across distinct controls. Competing
candidates or identical images through the cue prevent promotion.
These observations cannot establish internal hitboxes or rule out
terrain, occlusion or other unobserved causes. They do not award
objective progress or alter the gameplay policy.

### Learning a boundary when the display lags

ObjectAttribution.StudyBoundary uses the same callback as StudyImpact.
It is a private practice experiment. With an original pulse of n fields
(n at least three), it fits the original and double durations first.
It reserves n+1 and 2n−1 for validation, adding at most 24 forks to
the impact study. The ordinary StudyImpact call adds no forks. A null
Boundary means the required sweeps or sound evidence were unavailable.

Each sweep must have one transition from sustained losses to clear
outcomes, with the distinguishing input shifted against a fixed
background of controls. Only failures may have the sound cue. The
timing model assumes extending a pulse does not shorten the interval
of unsafe starts. Pulse.Predict returns true for predicted loss, false
for clearance and null for uncertainty. Between the two fitted
durations, the endpoints must agree. Validation counts abstentions
as ValidationTrials minus PulsePredictions. Any wrong prediction or
reversal of the duration ordering withholds the timing model.

ObservedPoseLag measures the first split in tracked poses relative to
sound onset at the adjacent losing and clear starts. Negative means
motion separated first. This includes input response and rendering.
It cannot establish the engine's internal display delay.

Gap tests a separate hypothesis about a hidden interaction radius.
Use the original release cue plus the nonnegative part of that lag
as a common observation field on every fork, even those without a
sound. Compare the minimum box gap in capture pixels through that
field. The same uniquely tracked approach must stay visibly separated
and the observation must precede every decline. The largest losing
gap and smallest clear gap must leave a margin of at least two pixels.
Both reserved durations must reproduce the alignment and classify
every trial using the original bounds. Ambiguous or late evidence
withholds Gap independently of Pulse.

Keep the result with its exact source, controls and image geometry.
Use Gap.Predict only for the same measured approach and time window.
It is retrospective evidence for a spatial threshold. Input timing
can predict a loss even when no collision has been established.

### Testing relative motion at the boundary

StudyBoundary also tests whether projected closest approach separates
outcomes at the same lag-adjusted field. It reuses the control sweeps
and requires no extra forks. BoundaryStudy.Motion is absent if there
is no common training alignment or pre-decline observation window.

The motion check accepts approaching components within one reference
body length. It subtracts the tracked reference centre from the other
centre every field, then fits a constant relative velocity over four
consecutive fields. Repeated images consume time. At least two changes
of relative position are required. Speed and signed radial closing
speed use capture pixels per field. AngleDegrees measures deviation
from a direct approach, positive clockwise on a screen with y down.

ClosestDistance projects the centre separation along the relative
velocity vector up to the original decline field, for at most three
fields. The closest point can occur before the end of that interval.
The model learns a local interval between the largest projected loss
distance and the smallest projected clear distance. The interval must
be at least two pixels wide. MotionBoundary.Predict returns null
inside that interval or for incompatible evidence.

Comparisons retains the adjacent starts of each sweep, including
competing components. ConflictingApproaches flags identical sets of
relative offsets and velocities leading to opposite outcomes across
those starts. Measured counts arms with at least one usable
vector, Competing counts the subset with multiple vectors and TooLate
counts declines at or before observation. A missing or ambiguous
measurement, changing identity, visible contact, inconsistent timing
or a nonclosing loss prevents promotion. The fitted bounds must
classify every reserved trial without adjustment. The prediction is
specific to this fork and image geometry. A correlation after the
sound can also reflect a response to an event.

### Refining a supported timing effect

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

### How an early response develops

After a verified early-input result, StudyResponse replays the four
prefix and continuation combinations in practice. Each path stops one
field before projected contact. The host samples the same frozen gauge,
image and stereo audio every field. Missing readings, changed timing
contrasts, an interrupted gap before confirmation or the absence of a
common starting value leave the original timing study intact without a
physical response record.

FirstGap is the start of the continuous separation containing the
confirmed effect. It can precede the gauge threshold. The conservative
gap compares the lower of the two high readings with the higher of the
two low readings. The study distinguishes a gain from a loss relative to
the last common reading. One step accounting for at least 75% of shared
loss suggests an abrupt change. At least three drops with no more than
60% in any one step suggest progressive loss. These are descriptions of
the measured interval. Quantized or slowly updated instruments can hide
intermediate changes.

A stable component chosen before comparing outcomes anchors four small
surrounding strips. A new dominant colour must be present on both lower
paths across FirstGap for at least three fields and absent on the higher
paths for the first two. ExclusiveThrough records when that contrast
ends, even when the lower paths remain in the region. A missing anchor
breaks the observation. LowerCue requires the same transient signature at
the same field on both lower paths relative to both higher paths. Silence
or absence of a matching transient is inconclusive.

These observations persist with the matching place and timing study.
A screen anchor need not be the player. A nearby colour, sound or pace
change cannot identify an object, prove a collision or authorize a
control. Only compact measurements persist in practice memory.

### Testing collision and terrain hypotheses

The optional Mechanism study is limited to confirmed early-input losses.
An abrupt drop suggests an impact. A progressive drop suggests continuing
exposure. Those patterns select tests. Neither a sound nor the shape of
a gauge trace can verify the explanation.

* An impact test requires a single compact track, separate from the
  reference in the fork or at a verified common arrival. Both lower paths must show it closing
  into contact by the first gap. Both higher paths must retain the track
  and stay clear, including the swept interval between samples. A missing
  target, competing contact or differing broad background can veto the
  test. A late track can veto attribution but cannot supply the causal ID.
* A terrain test checks that the new region extends across two adjacent
  strips and differs from the opposite side. Both lower paths must enter
  it and both higher paths must avoid it. A thin object, missing reference
  or interrupted exposure cannot establish time on that surface.

When the observations qualify, practice swaps the order of the two holds
at up to three pulse lengths. Within each pair, the total time on each
control, release and observation horizon are identical. Each private
path starts at the same fork. The first loss must follow the encounter
within a comparable delay. The more exposed path must still be measurably
lower at the last two fields. Verification requires at least two supporting
pairs and no opposing pair. For terrain, at least one pair must show both
a later entry and a later loss on the shorter exposure. An unexposed
comparison alone cannot establish that relationship.

Mechanism.Verified is conditional on visible evidence and these
interventions. Timing-dependent control effects and unseen interactions
can still confound the outcome. The result belongs to this fork and can
upgrade an identical older practice record. It never writes PlaceEffect.Cause
or authorizes a performance input. When verification fails, inspect the
blocker and pair measurements. The original timing evidence is retained.

### Objects first seen after the fork

CollisionSearch reports the initial compact candidates, how many had an
inconclusive path, the additional bound tracks and the number passing
the contact and bypass tests. A late track needs two distinct poses
matching uniquely in all four paths before the first gauge gap. Binding
checks colour, shape, geometry and area at the same fields. Later practice
trials must reproduce those poses and find their own local identity. An
unmatched arrival can veto another attribution. It cannot supply an ID.

If no direct candidate survives, raw components can still support a
separate proximity experiment. A growing component must have two common
poses and continuous unambiguous measurements to the first gap. The
learner checks the nearest approach to the centre of the reference using
the component box, measured in screen pixels. It selects by geometry
across the paths and abstains on a close tie. This is a screen distance,
not the distance to a physical hitbox. The interval includes the first
field with a gauge difference.

Both lower paths must pass closer than both higher paths. The original
distance ranges are fixed before swapping up to three additional pairs
of holds within the approach. The rest of the input is identical in each
pair. Repeated component trajectories are recorded, and a pair without
a new trajectory is inconclusive. The two paths must span both distance
ranges to test whether a closer pass predicts the same sustained response.
The results are stored as Passage. They cannot verify a collision, fill
in a missing bypass or grant an object an identity. A matching older
unresolved collision study can acquire the new measurements on retest.

If two early pulses bracket a change from the lower to the higher
response and the pass moves farther away, the probe can try one new
intermediate duration. Both orders are replayed. Boundary records
distance, whether each path is new, and which reference readings it
matches at onset and confirmation. A null result means the response
could not be classified. The midpoint does not change the original
distance ranges or the collision verdict.

When the midpoint leaves two adjacent early holds with different
responses, Passage.Timing tests the deciding field. The short and long
traces must match the lower and higher gauge histories respectively
through confirmation. The probe exchanges that one field of the longer
hold with a later field, preserving total time on each input, release and
observation horizon. It tries the next, middle and last available fields
before the first gauge difference or earlier repeated sound, whichever
comes first. Duplicate schedules are skipped.

Through is the last field before that deadline. FirstDifference is the
first different measured pose after the common binding, or zero for
indistinguishable trajectories. Distance measures the minimum clearance
to the reference centre. BoxGap measures the smallest gap between the
two visible boxes. Neither box describes a game's physical hit area.
CueContrast tests whether only the shorter hold produced a transient
at the original cue field against the higher reference arms. This checks
timing, not sound identity. Each shifted trial records the matching
pre-event trajectory separately from its sound and gauge outcome.
Missing poses leave the trajectory unknown. Delayed or inconsistent
gauge changes leave the outcome unknown.

If adjacent shifted trials have the same measured component trajectory
but opposite outcomes, the probe can bisect that interval twice. Contrast
records the nearest such pair and the first differing full image and
audio fields through confirmation, using temporary fingerprints. Zero
means no difference. Missing audio before a detectable difference gives
a null field. This can expose a hidden state difference even when the
whole visible history matches. A timing effect can rule out
total hold time alone, but cannot distinguish two objects that move
together or establish a collision with an unmeasured surface.

### Identifying an interaction by sound

PhysicalResponse.Audio is learned from the four initial crossover paths
before testing additional interventions. A field supplies eight stereo
energy measurements from SoundProbe. Two consecutive fields must show
a distinctive change against the same three preceding fields. The
signature stores their quantized relative rises, with common gain removed.
A candidate must occur once under both continuations of one prefix,
within one field of each other. A match anywhere before the indicator
gap on either alternative, ambiguous candidates, or missing audio during
discovery prevent learning. Either side can supply the event.

An event belongs to the saved place lesson. Lower says which indicator
trajectory accompanied it. The sound carries no universal reward or
object identity. LowerCue still reports the older retrospective transient
check, which uses reference audio and a later decay. Audio recognition
can succeed even when that check misses a shifted event.

For a new continuous observation, call `Listen()` on the saved
`InteractionAudio`. Feed each field of interleaved stereo PCM to
`listener.Add(stereo)` in order. An empty field breaks the history.
Create a fresh listener after a rewind. Onset and Recognized count
fields from the start of this stream. Only Recognized is the time the
match became available. No screen, input, future sample or comparison
branch is required at recognition time.

When an event starts near a field boundary, part of its attack can
enter the background estimate. The listener also checks the previous
three-field baseline if the intervening field contains a weaker rise
in the same bands. It still requires two matching fields. Consecutive
matching windows share an observation and produce one report. A
nonmatching window re-arms the listener. The same rules apply during
discovery and replay. Onset refers to the first of the two matched
fields, excluding any partial attack.

When both continuations have a consistent waveform, Texture stores
a second 16-byte signature from the recognition field. It measures
autocorrelation of sample differences at 16 short lags. Channel products
are summed separately so a sound can change sides. No PCM is saved.
For these lessons a matching spectral rise also needs a waveform match.
When another sound masks the rise, two successive energy increases can
instead trigger a comparison with the added signal. The earlier background
must be different, and the difference in autocorrelation must match the
learned signature. This is an estimate, not source separation.

Texture is optional. Old lessons continue to use energy alone until
a matching retest supplies the missing signature. Reuse the same sample
rate and field cadence as the recorded study. An event can precede
different outcomes, and a dashboard bar can reverse during a mode
change. Check other measurements before interpreting a match.

The study tests the frozen signature against subsequent private trials
before inspecting each trial's indicator readings. Trials counts hits,
misses, false alarms, quiet alternatives and unclassifiable paths.
MinimumLead and MaximumLead measure fields from recognition to the
reference indicator gap, not from onset or to any arbitrary screen
change. A trial must follow one reference history through confirmation.
These are related branches of one fork, not independent episodes.
No extra rollouts are requested. Neither a sound nor its validation
statistics can establish a collision, bypass or physical cause.

### Matching sounds to visible objects

When a crossover study learns a sound, PhysicalResponse.AudioSource
can identify a candidate by its colour and position at Field on the
common approach. Anchor identifies the fixed reference at this fork.
Through is the last field before the earlier of the two sound onsets.
The same cutoff applies to every path, including quiet alternatives.
No measurements at recognition time or during the later indicator
change can explain the approach.

The probe binds a compact, separate component in two consecutive
observations shared by all four paths. It requires unambiguous forward
and reverse matches up to the cutoff. The minimum distance from the
reference centre to the component box must come within half the
reference diagonal on both sounding paths. NearMax is the larger of
those two distances. FarMin is the smaller distance on the two quiet
paths. It must exceed NearMax by at least one pixel. A stationary
alternative can supply a quiet comparison. Missing measurements
cannot. Multiple qualifying components leave AudioSource empty.

The thresholds stay fixed for subsequent interventions. Counts
partition the same trials as Audio.Trials. NearEvents and FarQuiet
count new trajectories with agreement between sound, indicator
history and proximity. Repeated counts duplicate trajectories with
the same outcome, including replays of the original evidence.
Opposed counts contrary results. ConflictingPath flags the same
measured trajectory with opposite sound and indicator outcomes,
even between the thresholds. Missing evidence, an earlier sound
inside the visual window, mismatched audio and indicator outcomes,
and otherwise undecided distances count as Unknown.

Supported requires at least two fresh agreements on each side and
no opposition. ContactId is stricter. The independent mechanism study
must verify an object collision, the sound must identify the lower
side without misses or false alarms, and the same component must
follow the measured track into contact only on both sounding paths
by Through. The ID belongs to the reference branch. This leaves
PlaceEffect.Cause and its separate confirmation rules unchanged.
An older saved response can acquire this evidence on a matching
retest. No new rollouts or raw images are stored in the lesson.

### Estimating state hidden between screen updates

PhysicalResponse.State is a local predictor for two indicator histories
at a saved fork. A lower reading has no universal reward or penalty.
The predictor can learn from a study without sound or a verified contact.
It never changes the contact verdict.

Through stops before the first indicator gap, any earlier learned sound
on either discovery continuation, or an earlier transient on the lower
branch. It never extends beyond the two tested holds. Both original
controls are expanded to individual fields up to this common deadline.
The model measures input relative to the control that produced the
higher readings. Each field retains a fraction of the previous rate and
adds one for that control or zero for the other. The sum of those rates
is normalized by the sum for a continuous hold. Retention of zero
measures hold duration. Partial retention models fading momentum, and
full retention integrates acceleration. Earlier inputs can matter more
even when total hold times are equal.

In parallel, the probe averages changes in the spatial colour descriptor
relative to the starting image. This captures the path of visible changes
even if the final images coincide. Animation and camera motion can also
affect it. The four reference branches define two average motion patterns.
MotionWeight blends relative similarity to those patterns with the input
estimate. The learner chooses the widest gap between the two outcome
classes across the tested combinations. It withholds the model if no
combination separates them, if identical controls at the same fork
produce inconsistent prefixes or outcomes, or if either class has fewer
than two distinct measured prefixes.

Correct and Wrong score fresh interventions using only preceding
examples before adding the current label. Abstained includes the initial
reference examples. Repeated counts replays of the same input prefix,
including different suffixes. Unknown covers unusable measurements and
outcomes outside both reference histories. Aliases counts fresh trials
whose full image sequence through the deadline matches an earlier trial
with the opposite indicator outcome. Recovered counts correct advance
predictions on these trials. Adaptive trials from one fork are related.
Accuracy on the final fitted examples is a separate measurement.

To retest a stored PlaceEffect, start a new PhysicalResponseProbe at
the same fork and supply one picture per field through State.Through.
Call probe.EstimateState(place, inputs) with the actual input segments.
Momentum and Travel report the final rate and integrated position,
each relative to holding the higher-branch input throughout. MotionSimilarity
is the relative match to the higher motion pattern. Score below Threshold
predicts the lower branch. These are normalized filter values, not physical
units or probabilities. Use probe.PredictLower(place, inputs) for just the verdict.
The prediction needs no indicator or sound samples. It ignores later
fields and declines an unfamiliar control, a pointer impulse, a short
prefix or a different starting image. An identical image alone cannot
establish that two forks share internal state. The caller must retain
the lesson's source and frame cadence. The saved model carries the
first frame digest, two compact motion patterns, filter parameters and
counts. It does not store raw frames or control sequences.

### Transferring a response to an unfamiliar fork

The exact-fork predictor still requires the original first frame.
To test transfer during practice, give a new PlaceEffect with measured
early-input Timing to EncounterMemory.StudyResponse(target, sample).
It runs the same four reference paths and private interventions as
ObjectAttribution.StudyResponse. The returned Response is the local
study. Store it on the target timing as usual. Transfer is an optional,
temporary session recording how the source models performed. Existing
places loaded from memory supply the models. The session never rewrites
the source or uses its predictions as labels for the target.

For predictions before running follow-ups, use
EncounterMemory.BeginStateTransfer(target, sample). It samples only the
four references when there are eligible sources. These crossed holds
establish which control now leads to the higher indicator, the time
window and two new movement patterns. A target with a previously fitted
response is recalibrated from these paths. No target follow-up outcomes
are required. The section must use consistent indicator semantics and
field cadence. The order and duration of the two holds may change.

Sources need the same section and pair of held control sets, a different
source and first frame, at least two correct advance predictions, and
more correct than wrong. A source contributes retention, motion weight
and its normalized threshold. Input history is integrated over the
target window, with the control polarity and visual descriptors from
the target. A motion-dependent rule needs distinct target movement
patterns. Rules must separate every target reference. Conflicting
fits for one source frame are excluded and identical rules count once.
Calibration returns null when no rule qualifies.

Use a fresh PhysicalResponseProbe for each path from that target fork.
After Through fields, PredictLower(probe, plan) forecasts the lower
indicator outcome. BorrowedEstimates returns the direct estimates
individually. Project shows how each rule arrived at its vote.
LocalAverage gives a target-only comparison, even after all source
rules retire. These queries ignore suffixes, gauges and sounds and
leave the study unchanged.

A wide separation on the reference paths can make a visual rule look
decisive even when travel and visible motion changed together. For a
score strictly between the highest observed lower-branch score and the
lowest higher-branch score, the target evidence permits more than one
cutoff. In that case a motion-dependent rule uses the local average.
Input-only transfers and scores outside the open interval keep their
direct verdict.

The average includes every filter that separates all measured target
prefixes. This includes input-only filters. Pure vision counts once
because retention has no effect on its score. Each filter contributes
the width of its compatible cutoff interval, including the source
filter when present. The portion below the query score supports the
higher outcome. HigherFraction measures sensitivity to the choice of
filter and cutoff. It does not estimate an outcome probability.
StateAverage.Models counts all compatible filters. When the average
is used, StateProjection.Alternatives excludes the source filter.

Call Observe(probe, plan) on a completed intervention with indicator
history through confirmation and the original audio where available.
Each measured trial reports the borrowed and local forecasts made
before its outcome was used. BorrowedLower records the adjusted vote.
If sources disagree, abstain or retire, AveragedFallback records the
target average's verdict. An exact tie there defers to LocalLower,
the original widest-gap fit. PredictedLower gives the final choice.
The saved local rule and its accuracy still describe that single fit.
If the direct visual cutoff fails but the scores still separate both
classes, only the cutoff moves to the midpoint of the remaining interval.
The adjustment belongs to this fork. An impossible ordering, including
identical scores for opposite outcomes, retires the rule. A contradicted
input-only rule still retires immediately. Unknown and repeated trials
give no additional credit. A conflicting replay of the same input prefix invalidates the
session. Start again at a new fork. These estimates are evidence for
experimentation and never directly apply controls or confirm collisions.

### Forecasts from paired encounter samples

When practice has saved an AttributionTrial without an early-input
timing study, call EncounterMemory.BeginContrastTransfer with the
PlaceEffect, trial.Times, trial.Paths[0] and trial.Paths[1]. Supply the
two original holds followed by release, in the order of the controls
on the effect. Do not include the crossed paths in calibration.
The times must match ObjectAttribution.ObservationFields. The two
paths must start with the same scene descriptor. The first indicator
gap of at least .025 must persist in the same direction at the next
sample. The study declines unstable references or a short lead-in.

ContrastTransfer.Through is the last sampled field before that gap.
For a fresh plan at the same fork, PredictLower(plan, times, path),
LocalAverage and Project need only the observations through that
field. Pass the original field numbers. The queries ignore indicator
values and later observations. For each interval the study projects
the change in scene descriptors relative to the lower path onto the
difference between the two reference changes. This ignores motion
perpendicular to the distinguishing direction. It weights squared
velocity by elapsed fields and averages two estimates, one over the
whole prefix and one with older evidence discounted by .75 per field.
Each estimate is bounded between the reference scores of zero and
one. If either estimate falls outside that range before clipping,
transferred visual rules defer to the local average. An extrapolation
can otherwise look like an exact reference match. Identical reference
motion gives a neutral score of .5. Use
the same descriptor, indicator and cadence throughout the session.
An initial scene match alone cannot verify the identity of a fork.

Input integration advances by actual fields between observations.
An empty hold adds no drive to either control while momentum carries
forward. A release inside the forecast window makes even an input-only
source cutoff uncertain within the target gap. An unrelated control,
a pointer impulse or an entirely neutral prefix gives no prediction.
Sources require the same section and pair of controls as in a full
study. With no compatible source, InitialRules is zero and the session
offers the local comparison alone.

Call Observe with the completed path through Confirmation. Both
indicator readings at the gap and its confirmation must be within
.025 of exactly one reference pair. Other outcomes stay unknown.
Each distinct input prefix counts once. A conflicting repeat invalidates
the session. Unlike a full timing study, the paired forecast concerns
only those two readings. It cannot verify when the effect began on
the new path, establish a cause, or promote a saved physical rule.

### Learning the effect of control timing

The paired and full-rate studies can still make a local forecast when
every ordinary filter contradicts a measured outcome. This needs at
least two distinct prefixes on each side, including calibration paths.
Conflicting replays invalidate the session as before.

For each retention rate, CopperPlay tracks the time since a direct
switch, release or resumption of input. Each event sets its trace to
one, then the trace decays on each subsequent field. A fourth trace
measures the fraction of time spent neutral, weighted by recency.
Holding the same controls across consecutive segments creates no event.
Full-rate studies accept the original two held controls. Paired studies
also record neutral spans.

The study checks whether it has seen the same combination of events
at this fork. Matching timing or two different timing patterns for
that combination suffice. A pattern records the most recent field of
each event and total neutral time. Two measured prefixes with the
same outcome can also support testing new timing if they swap the
two controls on every active field and have identical neutral spans.
This tests whether the response could be shared across directions.
It still requires model agreement and cannot extend switch-only
experience to a release.

Each timing model blends one varying trace with a travel or visual
score. Both signs of the timing effect are possible. Each measured
outcome narrows the region of compatible blend weights and thresholds.
For a new prefix the study computes what fraction of this region would
predict the higher reading. Regions with negligible area are discarded.
StateTrial.Timing reports the range of these fractions across surviving
models and counts by event type. These fractions describe sensitivity
to the parameters. They do not measure the probability of success.

PredictedLower uses the timing forecast only if every surviving model
has a strict majority on the same side. A split, tie or absence of
support leaves the prediction unknown. Observe can still learn from
the measured outcome. The timing evidence stays at the current fork.

#### Overlapping switch constraints

For a direct switch between two held inputs, one response may require
both enough exposure to the first input and enough time after the
switch. Going too early or too late can produce the same other response.
When the transfer and local travel models cannot fit a rule, the study
tries both response polarities and two measures of follow-through.
One counts elapsed fields and the other counts fields actually held.
The comparison keeps the control order, direct switch and terminal
input fixed. Delaying the first hold or interrupting the second hold
can separate constraints that always move together in a direct switch.

For each explanation the smallest observed exposures inside the
window give the most restrictive pair of compatible minima. Reject
an explanation if an opposite observation also meets both minima.
Each limit needs a separate opposite observation that still meets the
other minimum. The learner refits from actual observations, so later
contradictions can remove a previously supported window.

`StateTrial.Window` and `TransitionPractice.Window` describe the local
forecast for an uninterrupted switch. All bounds count fields held
before switching, at the same prediction horizon.

* `FirstSupported` through `LastSupported` is the overlap all retained
  explanations support. It may contain just one timing.
* `EarliestPossible` through `LatestPossible` includes the margins still
  compatible with the evidence. Outside these bounds the model predicts
  the opposite response. In an uncertain margin `Window.Lower` is null
  and the usual timing models can still forecast.
* `FitsElapsed` and `FitsHeld` report which measures remain compatible.
  `InsideLower` describes the observed indicator reading. Neither
  polarity is assumed to be desirable.

During fresh paired practice, if unanimous neighbours overturn the
archive forecast, the learner can test a one-field interruption inside
the second hold. It keeps both the switch time and final input fixed,
and screens the two possible outcomes before requesting a trial. At an
uncertain margin it can instead change the initial exposure while
keeping the second hold intact. A decisive window can end practice
without another trial. These predictions are local to the current
fork. The physical mechanism remains uncertain. If every field of both
holds is indispensable, the only activating input at this horizon may
be the withheld target itself. Fixed-horizon trials alone cannot
establish a window in that case.
LocalAverage, the saved single filter and its counters keep their
original meanings.

#### Practising across observation horizons

When a private checkpoint can run up to two fields past confirmation,
the host can opt into `ContrastTransfer.PracticeAcrossHorizons`. Supply
the same archive and fresh samplers as for `PracticeTransitions`, plus
an independent `extensionBudget`. Zero keeps the original deadlines.
The host must restore the same checkpoint for each trial, observe the
requested times and return one sample per time. The extended plans
shift the forecast field and both subsequent readings together. Earlier
observation times and the original forecast deadline stay unchanged
for the target.

The planner looks for agreement between both immediate neighbours
and an interrupted second hold, with no separating reference motion
or remaining donor rule. It tests a duration hypothesis only when
the existing local observations are compatible. It never requests
the target prefix, even with a longer continuation.

* One field later, continue the later neighbour's second hold. Compare
  with the same plan interrupted for one field before its final input.
* At that same horizon, isolate the first control. Compare releasing it
  at the disputed duration and one field earlier. Require a transition
  in the response in both comparisons before changing the prediction.
* If two more trials are available, extend the uninterrupted hold again
  and compare it with a gap followed by enough active input to restore
  the original total. This checks whether the response survives a break.

`TransitionTrial.ExtendedThrough` gives the actual horizon for a longer
trial. `ExtendedCount` is the part of `FreshCount` charged to the extension
budget. Each attempt counts, including an unreadable outcome. A mismatch
or missing observation stops the comparison. Completed measurements
remain in the study under their full, longer inputs so that a later call
can resume. They never train the ordinary short-horizon travel model.

`Window.FromExtendedPractice` identifies this inference.
`InterruptionTolerated` is null until the second pair of longer trials
is conclusive. A false value means the tested interruption lost the
response even with equal active time. The inference assumes the first
control's isolated duration requirement also applies after switching,
and that shifting the reading time preserves the response scale. A
change in either mechanism can invalidate that inference.

#### Comparing delayed responses around a transition

When the duration test does not apply, the same method can compare
the two one-field neighbours of a disputed transition. Observable motion
and surviving transferred rules do not preclude this direct comparison.
It also works for releases and multiple switches. Each neighbouring
input must preserve every phase and change just one transition. Priority
goes to opposite measured outcomes, then to an unclassified neighbour.
Agreement alone does not trigger a replay.

At each of the next two horizons both alternatives continue their final
state, including a neutral tail. A new pair costs two trials from the
same extension budget. Completed readings can be reused within the
study. An invalid frame or missing reading interrupts the comparison.
The trial status `paired` reports a usable reading without assigning an
outcome from the earlier clock.

`DelayedTiming` records the later-minus-earlier indicator gaps for both
readings at each horizon. `Edge` counts fields before the original
transition. `LaterHigher` selects a direction only when both horizons
agree and all four gaps reach 0.025 in that direction. This preference
compares alternatives. It leaves the original prediction unchanged.
Hosts can replay the suggested adjustment at the original duration to
check recovery and objective progress before using it.

#### Verifying a timing preference

A preference answers which neighbour had the higher readings. Both
neighbours can still lose to the original action. `PreferredPlan` carries
the one-field adjustment on the actual input sequence, including any
controls that resume after the forecast. Never apply the offset to an
unrelated midpoint.

`TimingSearch.Select` scores the nominated switch and its preferred
neighbour against the winning reference. It can also reconsider the
best distinct recorded sequence with a stronger mean and no loss at
the final reading. Pass only recordings from the same private fork and
observation schedule. A separate study of that challenger can nominate
another adjustment. When its duration changes, both constant controls
get the same duration as a comparison. A better hold may win outright.

All checks use the original deadlines and end in a release, leaving at
least the last observation interval for recovery. The search makes at
most six direct verification replays plus one extra study. Archive scores
only nominate plans. Selection requires a fresh measurement, a higher
time-weighted mean than the incumbent, no final regression relative to
the original reference and a comparable final scene. `Selection.Checks`
includes unsuccessful attempts. The winner excludes trailing recovery
fields but retains pauses between inputs. Verifying objective completion
still requires independent evidence.


### Practising uncertain control transitions

Call `ContrastTransfer.PracticeTransitions(target, times, prefix, budget, sample)`
or `StateTransfer.PracticeTransitions(prefix, target, budget, sample)` in
private practice. Use the same input sets, fork and observation format
as for prediction. The target needs only the prefix through `Through`.
The sampler must start every trial from that checkpoint and return the
requested observations. Keep the performance run separate. No sampler
is called by `PredictLower`.

The learner moves one switch, release or resumption earlier and later,
starting with one field and doubling the offsets within adjacent holds.
It can also swap the two active controls without changing event times.
When possible it tests both sides of a boundary before adding examples
on the same side. Generated paired trials release after the prefix and
run through `Confirmation`. Full-rate trials continue the last hold to
the original release, then observe through the field before projected
contact. Neutral intervals inside the prefix require a paired study.

When replaying a short comparison from `ObjectAttribution.Experiment`,
reverse the complete input segments, keeping the duration attached to
each control. For an odd number of active fields this also moves the
switch by one field. Swapping only the held sets at fixed times creates
a different practice trial. Check the replay against the archived scenes
before learning from a reconstructed plan.

For offline practice, pass an optional `available` array of recorded
input plans covering the observation horizon. The learner ranks inputs
without seeing the recordings. It accepts variations in the duration
of the same ordered holds, matched reversals, or a single replacement
at fixed transition times. The sampler receives a canonical plan with
adjacent identical controls combined and the continuation clipped to
the requested horizon. Match by field inputs, not segment boundaries.
An empty array supplies no recordings. Omitting the array generates probes.

#### Requesting fresh practice after archive lookup

Both study types also accept a separate checkpoint sampler. Pass a
non-null array of archived plans and independent limits for the two
sources. For example, a paired study can use

```csharp
var result = study.PracticeTransitions(target, times, prefix,
    budget: 3, sample: ReadRecording, available: recordedPlans,
    freshBudget: 3, freshSample: ReplayPrivateCheckpoint, cancel: cancel);
```

The archive callback receives only plans from the supplied library.
The fresh callback receives generated plans and the same observation
deadlines. Restore the original private checkpoint for each fresh trial.
The learner keeps measurements and timing comparisons from the archive
in the same study. It excludes the target, measured inputs and all valid
recorded prefixes from generation, even when the recording was inconclusive
or the continuation differs. Every attempted trial consumes one unit of
its own budget. A zero fresh budget prevents checkpoint execution.

After archive exhaustion or the archive limit, `FreshReason` explains
which evidence was missing. The decision uses the target prefix and
measurements already taken. It never uses the target outcome.

| Reason | Evidence |
|---|---|
| `undecided` | No forecast is available. |
| `split outcomes` | The same control order produced both outcomes. |
| `untested duration` | No new measurement and fewer than two comparable releases. A steady input can have the same normalized travel for every duration. |
| `no measurement` | No new measurement and neither the local estimate nor the timing models strongly support the forecast. |
| `indistinguishable motion` | The recorded trials with usable outcomes all match the target's visible prefix, without support for the forecast from the same control order. |

An already measured target, a conflict, or a supported early stop ends
practice without a fresh request.

`ArchiveStop` and `AfterArchive` describe the archive stage. `FreshReason`
also exposes a request when no fresh sampler is configured. A request
can yield zero trials if no new eligible plan exists. `FreshCount` and
`TransitionTrial.Fresh` report actual work. `Stop` and `After` describe
the final result. For generated-only practice there is no archive stage.

#### Selecting trials

When fresh practice starts without a new measurement, the planner
can move a one-field input earlier and later without changing its
duration. It needs two free trials and enough room on each side to
preserve the neighbouring phases. This separates the effect of moving
the pulse from the effect of making it longer.

For a direct switch between two held controls, the trials one field
earlier and one field later can give opposite answers. If the share of
active fields falls exactly halfway between the remaining compatible
cutoffs, a wider timing shift cannot resolve that tie. With fresh paired
practice available, the planner can keep the switch time and release
the second control one field early. Both controls must still occur.
The trial spends one remaining slot and follows the usual exclusions
for archived and measured prefixes. The learner fits the observation
at its actual duration. It never assigns that outcome to the target.
An inconclusive trial consumes its slot and is not retried in this call.

When fresh observations overturn an archive forecast or leave it
undecided, the planner can also test a split one-field boundary with
the timing models. This requires paired practice, no remaining donor
rules and no motion difference between the reference paths. For each
candidate the planner fits both possible outcomes in a separate study.
It looks for a trial whose two outcomes give different, definite
forecasts. Only the actual checkpoint observation updates the learner.

* If switching earlier favoured the first control, keep the second
  hold intact and delay the start by one field. Otherwise keep the
  approach and release the second control one field earlier.
* For a release, keep the original hold and release time. Try a
  single field of the other control during the idle span, starting
  with the latest possible field. If one side lacks a second example,
  a one-field lead-in can make a later comparison informative. This
  requires two slots and an eligible follow-up. The planner reassesses
  the comparison after observing the lead-in.

These trials cannot establish that the altered field has no effect of
its own. Agreement between the two neighbouring timings also cannot
rule out an isolated response between them.


When several shifts of one edge are equally close and have the same
priority, the learner tests the one that gives a larger share of active
fields to the control associated with the opposite forecast. This choice
uses only the proposed inputs. The learner still tries to measure both
sides of a boundary. If a probe gives no clear outcome, it tries other
nearby edges before widening that comparison.

The timing model needs at least two measurements of each outcome.
If releases one field before and after the target agree but the model
still abstains, practice checks for a lone example of the other outcome
with the same held input. When available, it tests a release farther
out on that side. The trial must still produce a measurable result
before it contributes evidence.

An active input lasting one field between two different neighbours
can only get shorter by disappearing. After measuring an extension to
two fields, the planner can test zero fields by letting the displaced
neighbour take that field. This keeps the other boundary fixed. An
inconclusive extension cannot unlock this comparison. The shorter
plan counts as a separate observation with its own sequence.

An unresolved switch followed by a release can also be compared with
holding the initial control until the same release. The generated plan
removes the switch and leaves the release fixed. A recording at another
release time qualifies only after the learner measures a switched plan
with the same control order and that release time. This helps separate
the effects of switching and duration. It does not label the target or
relax the agreement required of the timing models.

For a switch followed by a release with an existing forecast, reversing
the inputs at an unfamiliar release time can confound order and duration.
Practice defers that reversal until it has measured the target input
order or a plan with the same uninterrupted exposure and release time.
The reference holds can supply that measurement.

When a paired study has only its two calibration holds and the recording
library offers no usable ordinary probe, the planner can try a different
ending. The plans must share at least one transition, with at most one
change in the timing of the shared transitions. One plan adds a single
final hold, release or resumption. A shared neutral tail must start at
the same time and is excluded from the overlap calculation. More than
half the remaining fields must agree. Each shared phase must overlap
for at least half the longer duration, except the last common phase,
where the extra transition can cut the phase short and the shorter
duration is used. Practice tries the nearest eligible plan first and
disables this fallback after the first usable measurement.

When a target already has a forecast and contains multiple transitions,
the learner checks that each corresponding hold and neutral span overlaps
for more than half of the longer span. A shift of a single edge by one
field is always eligible. Wider changes can qualify in two ways.

* With partial overlap in every span, a measured reversal at the proposed
  timing lets the learner complete a comparison of opposite controls.
* A measurement of the same sequence on the other side can bracket
  the target. Each transition time must fall at the same fraction
  between the two plans. For example, switch and release at fields
  6 and 12 are halfway between offsets (3, 6) and (9, 18).

The learner checks again after each measurement. An unmeasured plan
cannot support another. The stop reason `no comparable timing` means
alternatives remain but none qualify. Exact reversals and substitutions
keep transition times fixed. Single transitions and targets with no
initial forecast retain the wider search range.

Each sampler call costs one unit, including an inconclusive trial.
Previously measured prefixes, the target prefix and equivalent plans
with different continuations cannot be selected. A strong prediction
alone does not establish that the transition has been tested. Early
stopping normally requires two matching outcomes for the same ordered
holds and either strong local support or agreement of the timing models.
For a single switch, a release substitution tests a different transition.
The planner can skip that substitution when a measured switch in the
target order and a reversal at the target timing both support the
forecast and no measured switch in the target order disagrees.
Each measurement goes through `Observe` before the next selection.
The result reports the forecasts before and after practice, the stop
reason and the attempted plans with their outcomes. An unusable target
returns null. Cancellation leaves earlier completed measurements intact.
The study stays local to the fork. A changed forecast cannot verify a
cause or promote a persistent lesson.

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

Single-sample interruptions require the same raw support as longer gaps.
For a narrow region shrinking against a fixed edge, three tracked
observations must establish the contraction. A single unassigned component
must keep that edge, depth and transverse position while shrinking by at
most one quarter per sample. Two distinct measurements after onset must
continue the contraction. This verifies separation only across the narrow
axis through onset. No component receives a replacement identity.

Matched bypasses use the same gap checks. A path that remains measurable
through onset but loses support later can only establish partial clearance.
FullRecovery requires evidence through the final sample.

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

## Checking local timing gains against a recording

`TimingSelection.Winner` compares a short probe with its own recovery
period. The next recorded input can change that result. Use
`selection.Propose(step)` with the zero-based input index to carry the
source observation and active command into `RouteTiming.Search`. Build
each `TimingStep` from the observation **before** its recorded input.
Use one recording and one starting state per search. An edit can replace
held sets only. Relative motion elsewhere is replayed unchanged.

Search overwrites exactly the proposed fields, including internal releases.
The next untouched field keeps its original input and time. Duplicate,
unchanged, stale and overlong edits are skipped. The replay callback
receives the whole schedule and may reuse an identical prefix. It must
measure the complete continuation to the common deadline. Return null for
unavailable evidence. Use the same independently verified milestone count,
higher-is-better progress scale and deterministic finish fingerprint for
each trial. A short probe's gauge is insufficient for this comparison.

Single improvements are tried together in descending order of observed
benefit. Each addition must improve on the best replay so far. Fewer
milestones cannot be offset by a better secondary measurement. The confirm
callback must independently replay the selected schedule from the origin.
If any outcome field differs, the result keeps the original inputs. A null
review means there was no usable baseline. Confirmed means the gain was
reproducible on this recording. It does not certify completion, optimality
or transfer to another state.

### Practice across sessions

`TimingMemory` is a serializable store for one exact practice boundary.
The host provides its scope and a key for the complete history preceding
each proposal. `Remember` deduplicates proposals and retains up to 64.
`Begin` moves up to twelve matching proposals to a pending attempt along
with its reference recording and exploration round. Persist that state
before leaving the attempt. A restarted host can then finish the review.

After `RouteTiming.Search`, call `Complete` with that attempt's ID.
Only a confirmed improvement records its accepted edits and both outcomes.
On reuse, rerun the accepted edits against the saved reference and require
`Reproduced` before using any input. The host owns atomic writes, validation
of stored data and the limit on how far a practice replay can advance.

### Sampling integrity

The sampler receives private copies of the input plan and observation times.
Return observations at exactly those times from the same starting checkpoint.
A missing result or a modification to either request is counted against the
trial budget as unknown and supplies no evidence. The host remains responsible
for verifying the checkpoint and the inputs actually executed.

### Delayed credit at a checkpoint

Use a separate `ContinuationPractice` for each exact planning boundary, objective
and observation horizon. Restore that checkpoint privately. Fingerprint each
candidate and suffix from the complete timed inputs, including neutral spans.
Pass candidates in immediate preference order. Include the actual decision
and alternatives. The host can revisit earlier decisions from latest to
earliest after either a success or a failure, keeping the remaining inputs
fixed within each comparison. Never splice in a state from the other branch.

`Reconsider` requests only missing or uncertain trials, stopping before a
partial comparison would exceed the replay budget. The host must verify the
start, run the action and continuation consecutively and return full state
identities at both boundaries. Report risk across the entire trial. A missing
observation is unknown. A confirmed loss cannot count as progress. Pass null
for progress when risk is unknown or lost. The session holds up to 256 trials.
It is single-threaded. Discard it on a goal, input mapping or simulator change.

`Rank` compares the same suffixes at the same horizon. It prefers more safe
measured outcomes, then fewer losses, then paired wins minus defeats and
finally advances. Ties preserve the host preference. Unmatched observations
do not vote. Counts describe the chosen probes, not success probabilities.
Inspect the counts before choosing. If no candidate has a safe measured
continuation, gather more evidence or fall back to the host recovery policy.
The ranking never authorizes replay or proves completion. Verify the actual
state and reassess the next decision before applying further input.

### Adaptive continuation planning

Call `AdaptiveContinuation.Plan` with an exact live boundary, legal simultaneous
digital inputs, one to eight stage lengths (4–120 fields each), a search width
of 2–8, and a total simulated-field budget. A variation index rotates the
action menu across practice attempts. An optional first macro can carry a
previously successful suggestion from the same checkpoint and objective.
The planner generates alternatives itself, including a neutral comparison.

The host owns the isolated snapshots. For each callback, restore the requested
snapshot, apply exactly the supplied macro, and keep the resulting snapshot
available for later probes. Return the actual start and end identities, risk
for the whole segment, an absolute objective value (higher is better), and
whether the observed result is stable. Calibrate the lead margin in those
same units. A stable leader with sufficient separation stops the search early.
Otherwise, the surviving branches receive a common newly generated continuation
until they separate or a complete additional wave no longer fits. Unknown
and losing branches cannot win. A losing continuation does not establish that
every other possible continuation would fail.

A null result requires a host recovery decision. A budget or depth limit can
return a provisional choice without evidence of stability. Apply only the
first macro after rechecking the live anchor. Verify the actual endpoint
against Expected, discard speculative state on drift, and plan again. Neither
a stale hint nor a simulated endpoint is a completion certificate.

### Remembering practiced moves and delayed losses

Use one `PracticeJournal` per game configuration, objective and practice origin.
Supply separate fingerprints for the edition/control configuration and objective.
Keep the same time units, normalized progress scale and observation cadence.
The origin is an exact checkpoint. A host should choose its own trusted private
file per scope and use one writer. Load only a previously saved file.

1. Before acting, pass the verified path ending at the current planning boundary
   and three recent CourseFrames to `Plan`. Exact matches take priority.
   Similar moving views can seed a fresh simulation when no competing movement
   has comparable support. A warning disables approximate suggestions.
2. Execute only after the usual live boundary and control checks. Verify
   the actual endpoint against the expected state. Keep a copy of the pre-action
   frames, original plan and the actual start and end for later assessment.
3. Call `Observe` with that decision and the confirmed path including both
   endpoints. Credit a safe advance only once the confirmation margin has
   elapsed. Unknown observations cannot teach a move. Report a verified loss
   even when notification arrives later. The margin estimates the time
   between the last actionable point and loss notification.
4. Save after learning. The versioned file retains up to 128 movements
   and 64 distinct loss paths, with at most 512 points per path. Loading
   validates the archive before replacing the current journal. Save uses
   a flushed sibling file and replacement. No raw frames or emulator snapshots
   are stored. Keep the file private as it contains inputs and state identities.

Two independent terminal identities supporting the same recent progress
pattern can trigger a warning. A guarded search must cover the estimated
lead plus the notification margin, even when a short probe appears stable.
If the budget or stage schedule is insufficient, Plan can return a null
decision. The advisory restart index refers to the current verified path.
Never substitute a historical state on visual similarity. A loss in the
exposure window withdraws an affected hint, without banning the action.
These observations do not establish causality or guarantee future safety.

### Comparing survival and loss

Use `PracticeJournal.Compare` after two verified, isolated simulations from
the same full checkpoint and revision. Change one timed macro. Run the same
subsequent controls for the same duration on each resulting state. Supply
a scope fingerprint of the complete timed suffix, including neutral spans.
The host must verify the input trace and outcome across the whole interval.
If a visible loss notification may still be pending, extend both simulations
or report Unknown. Matching labels or moving pictures alone cannot establish
a controlled comparison.

Only a safe result paired with a confirmed loss supplies a preference. Repeated
copies of the same experiment cannot add support. The journal stores up to
64 pairs. Version 2 reads version 1 archives with no prior comparisons.
A preference applies at the original state or, with support from at least
two distinct starting states, as a probe in similar visual contexts.
A reversal under a different suffix removes the unconditional preference.
Conflicting alternatives yield no contrast suggestion. ContrastSupport reports
the supporting comparisons. A preference does not cancel a danger warning
or override an unsafe result in the current simulation.

To preserve an intermediate success, call Observe with the verified path
through a healthy confirmation point after the move. Check sustained progress
and allow the notification margin before labeling the section safe. A later
loss can then be recorded with the longer path. Exclude ambiguous sections
near the terminal animation. Keep passive follow-up separate from active play.

### Optimizing safe progress

Call `PracticeJournal.PlanProgress` when the host can measure objective
progress independently of score. Existing `Plan` calls keep their original
value-based ranking. Use the same signed integer scale for the verified
path's `PracticePoint.Height` and every private `HorizonSample.Progress`.
Higher values must consistently mean closer to the objective. For example,
use verified checkpoints reached, distance along a route, or constraints
satisfied. Use a new journal scope when the objective or its scale changes.
A region change resets the selected route's stall comparison. The progress scale must remain
comparable across any region transition inside a probe.

```csharp
var decision = journal.PlanProgress(start, path, recentFrames, legal,
    stages: [60, 30, 30], width: 3, budget: 360,
    minimumAdvance: 2, variation: attempt, simulate: Probe);
if (decision.Plan is { } plan)
{
    // Recheck the live anchor, execute only plan.First and verify plan.Expected.
    var measured = plan.Progress!;
    // measured.Advanced describes the simulation. Observe the actual outcome separately.
}
```

With a confirmation margin of 30 fields this schedule can compare three
moves at 60 and 90 fields and, if necessary, again at 120 fields. The first
stage is the move. Subsequent stages apply identical controls to surviving
branches. The default `ProgressFollowup.Neutral` tests retention after release.
Use `ProgressFollowup.Generated` for games where the player must keep acting.
These controls run only in isolated simulations. Each probe must report risk
over its entire segment. Missing progress, unknown risk or loss removes that
branch. If the time budget cannot cover the required confirmation interval
or a longer learned danger warning, the planner abstains.

The planner compares the lowest reading in the trailing confirmation window,
including the closest sample at or before its start. The lower bound applies
only at sampled boundaries. This allows a setup move to pay off later while
rejecting a last-instant spike as evidence of sustained progress. Rank by
this retained reading, then stability and original candidate order. The
ordinary Value field still needs to be finite but does not vote here.
MinimumAdvance sets the meaningful gain and early-stop separation. With no
advance, a safe hold or retreat can still win. Inspect `Progress.Advanced`
before treating the result as progress. Never train a skill from a prediction.

After two nominal steps without a net gain of MinimumAdvance in the same
region, the planner spends the available lookahead and tries a different
activation time when a candidate slot is free. It keeps the neutral reference
and a recalled suggestion. A stall never relaxes risk or confirmation checks.

For delayed loss notifications, set the optional `releaseCheck` to the required
number of safe fields after the first move (0 disables extra checks, maximum
960). Use it when releasing the controls is a meaningful fallback. The planner
first ranks equally timed progress probes. It then tests the leader under
neutral input, starting at its exact first endpoint. Already checked neutral
spans count toward the requirement. A generated follow-up never counts toward
a release check. Supply risk for the whole interval on each additional probe
of up to 120 fields. These probes test safety only and need no Progress reading.

A loss or unknown risk vetoes that choice. The next candidate must pass its
own check in full. An accepted alternative reports `Stop == "release-veto"`.
`ReleaseFields` counts the observed neutral interval, and `ReleaseVetoes`
counts candidates rejected in this final check. The planner reserves room for
one complete check before deepening a comparison. It returns no plan if no
candidate qualifies within budget. For example, three 60-field moves with two
30-field neutral follow-ups and a 120-field release check require at most
3 × (60 + 120) = 540 fields. Include extra budget if generated follow-ups
are used. Safety is conditional on the tested interval and controls. Replan
after each live move and reassess danger before changing the controls.

#### Shorter decisions on a plateau

Call `ScheduleProgress` once per normal decision window when using neutral
follow-ups. It may split the window into two equal parts after a stall. This
changes how often the controller sees the real game. Both parts draw from
the original budget. For example, with a 30-field margin, stages [60, 30, 30],
width 3, a budget of 540 and a 120-field release check, each half gets stages
[30, 30] and a budget of 270. The two decisions still cover 60 live fields.
The scheduler keeps the original window if an equal split is impossible or
each half cannot fund the confirmation probes and one complete release check.
It accounts for the current danger warning. A new warning at the midpoint can
still cause the next plan to abstain.

```csharp
var schedule = journal.ScheduleProgress(start, path, [60, 30, 30],
    width: 3, budget: 540, minimumAdvance: 2, releaseCheck: 120);
for (int i = 0; i < schedule.Decisions; i++)
{
    var decision = journal.PlanProgress(start, path, recentFrames, legal,
        schedule.Stages, width: 3, budget: schedule.Budget, minimumAdvance: 2,
        variation: attempt + i, simulate: Probe, releaseCheck: 120);
    if (decision.Plan is not { } plan) break; // Delegate to the host recovery policy.
    (start, path, recentFrames) = ExecuteAndVerify(start, plan.First, plan.Expected);
}
```

Here ExecuteAndVerify is host code. It must check the live start, apply the
first macro once, compare the actual endpoint with Expected, and return a
fresh path and observations. Keep the nominal journal step unchanged across
short decisions. For a known pause, allow time for both the interruption and
delayed loss notification when setting releaseCheck. Pass the same value to
scheduling and planning. Record the active result separately from any passive
follow-up. No finite check guarantees survival beyond its endpoint.

### Adaptive danger planning

Use PracticeJournal.PlanAdaptive in place of PlanProgress for neutral follow-ups
when a warning can exceed the normal schedule. The host still verifies the live
anchor and expected endpoint. On a warning the planner reserves the longer of
the required release check and the predicted danger lead plus notification
margin (with at least a full margin after the move). It screens equally timed
moves, then extends promising branches with neutral segments of up to 120 fields.
Only complete safe trajectories with observed progress compete. If the ordinary
planner abstains without a warning, remaining budget can fund a rotated escape
menu. Stop reports danger or escape for these paths. A null result delegates
recovery to the host and never establishes that waiting is safe. Keep calling
Observe on confirmed intermediate advances as well as recording later losses.

### Active reuse in PlanAdaptive

Recall stays conservative. For simulation only, the adaptive planner can also
try competing moves from confirmed lessons within a maximum three-frame
descriptor distance of 24. Static or low-contrast views cannot trigger this
broader lookup. An existing contrast recommendation takes precedence.
At most two distinct legal proposals are screened, leaving a slot for a fresh
candidate. The same field budget, warning horizon and neutral release check
apply to both. The planner ranks completed safe traces by retained progress.
A remembered move never transfers its old endpoint to a new state.

SkillProbes counts remembered roots actually simulated, SkillVerified counts
those with complete safe progress observations, and Stop "skill" identifies
a selected remembered root. These counters do not imply successful execution.
Check the observed join and delayed outcome before calling Observe.

### Confirming a completed practice route

Use one PracticeJournal per exact origin, edition, control layout and objective.
The host supplies positive evidence for goal and loss. Classify returns Unknown
when both are missing or contradictory. A disappearing status display alone
does not establish either outcome. Only pass a confirmed loss to Observe as
StrategicRisk.Loss. End the recorded steps at the confirmed milestone even
if play continues and ends in a loss later.

Call ConfirmRoute with the live result and up to 512 RouteSteps, each with a
legal digital macro and the actual post-move state digest. The replay callback
must operate on an isolated fresh restore, check the supplied boundary against
the emulator, execute the request and return the actual boundary and result.
Return Unknown at intermediate boundaries. The final goal must be independently
observed. ConfirmRoute returns replay success. Up to four distinct routes are retained.
At capacity a new win may replace a stale route only. RouteCount reports
stored routes and RouteConfirmations totals their successful checks.

Save and Load include these routes in archive v4 and still accept v1 through v3.
RecheckRoute takes a zero-based route index and uses the same private replay contract after loading. Never trust
a count as permission to execute a move. A mismatch on replay resets the selected route's
count and leaves the path available for a later recheck. An unrelated start
is rejected without changing the count. Only promote an isolated candidate
after a successful check. Count these checks separately from independent play.

### Speed experiments on completed routes

TryShortcut tests one PracticeEdit against a confirmed route in this journal.
Back counts moves backwards from the last non-neutral move. Remove deletes
one to eight moves. Trim instead shortens one move by a field count. A donor
index replaces the deleted window with one move at DonorBack in another
confirmed route. These offsets generate hypotheses only.

Restore the exact prefix checkpoint in probe, including input and timing.
A donor contributes controls only. All state digests from the change onward
come from new execution. Return Unknown while continuing, Loss to abort, or
Completed at the first positive observation. Use the same observation cadence
for the original and the candidate. A final step may end after only one to
three fields. Other steps still require at least four. A shortened sequence
may coast with neutral input, bounded by the original duration minus one field.

The verify callback must start independently from the journal origin, without
reusing probe results. It must reproduce every boundary and goal. Only then
can ConfirmRoute retain the candidate. TryShortcut returns an independent copy
even when all four slots are occupied. For a speed search, keep the shortest
returned Steps separately and confirm them in a dedicated journal before saving.
Each trial is bounded by 512 steps and one complete verification. Limit the
number of edits at the caller and pass a cancellation token for long runs.
The objective here is elapsed fields only. Evaluate score and other constraints
separately before promoting a route for a different objective.

### Continuous speed optimization

Call PracticeJournal.OptimizeSpeed with a budget of 1 to 256 edit attempts.
Each batch first replays the fastest seed from the exact origin. A missing
seed, wrong anchor or failed seed check returns null. Verification must
reset its private emulator on the origin and cache snapshots at each exact
boundary for probe. The TryShortcut callback contract applies to each edit.

The search first tries deleting individual moves from the end back, then
shortening moves, borrowing controls from confirmed routes and trimming one
field. Every strictly faster full replay immediately becomes the next source
and restarts the scan. The separate record leaves the four donor slots intact.
Exhausted means this finite scan is complete, not that the route is optimal.
A new donor or changed donor eligibility restarts the scan.

Save after each batch, and after cancellation if progress should survive.
Load restores the record and next edit from journal v4. A cancelled edit
is retried. A returned SpeedRecord is a deep copy for inspection and private
verification only. Even after loading, never dispatch it to a live game on
the strength of its saved fields alone. Speed does not constrain score or lives.
