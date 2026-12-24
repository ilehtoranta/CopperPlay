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
RecoveryOnly segments must cover at least eight pixels, span at least two
pixels on each axis, fit within half the display on each axis (measured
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

LostTrack is a count of pairs. One missing region can interrupt many
comparisons. GapExpired counts a seventh missing sample, MissingAtOnset
counts a shorter unresolved gap at the first gauge split, and
PossibleContactDuringGap and UnsafeReturn count unsafe comparisons.
These four disjoint reasons sum to LostTrack. ReacquiredPairs can overlap
the final outcomes.

A comparison can resume after a gap only with fresh measurements on
both paths and renewed separation on the same axis. The first returning
observation cannot establish a contact. Losing a track on the bypass
after a suspected contact still disqualifies the comparison. ReacquiredPairs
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
