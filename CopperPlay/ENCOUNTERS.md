# Learning from route encounters

EncounterTracker detects relative approach between visible components after a
reversible visual gauge has been identified. Candidate pairs use track motion,
relative position, size, gauge level and change, and a sampled colour grid
around the projected meeting point. A pair of components may belong to one
sprite. Overlapping image bounds are only a hypothesis about interaction.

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
