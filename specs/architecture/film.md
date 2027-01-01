# Film review and production

Keep v1 `.film.json` separate from sprite and vector documents. Bind ordered,
uniquely keyed shots at an integral rate dividing 48,000. Each declares length
independently of its PNG pins. A still is an explicit hold. Sequences map
zero-based frame numbers to relative paths and lowercase SHA-256. Supply
straight RGBA8 PNGs for shots and artwork, including opaque images. Missing
slots are incomplete: review can publish diagnostics, but a production
range with any hole cannot publish. Never skip, substitute or implicitly
hold a frame. Changed pins, unsafe paths and malformed content refuse
publication. Compare consecutive decoded samples within each sequence.
Flag duplicates, freezes and large changes separately from intentional cuts.
Report exact frame/time and selected moments in an offline storyboard and sheet.

Compile ranges on an integer clock. Adjacent clips cut or fade through
black. Independently pan and zoom the shot between two contained source
rectangles over its full duration. Composite pinned title and caption
artwork above it in declared order with checked safe rectangles, linear
position and opacity endpoints. Use the presentation renderer and document
sampling and alpha behavior. Place canonical mono 48 kHz PCM16 WAV cues
at exact frames; reject overlap by default, overrun and silent truncation. Publish a
deterministic Motion JPEG AVI with explicit lossy warning and optional PCM,
or numbered lossless PNGs and synchronized WAV for an independent editor.
Record input revision, range and output hashes. No external executable
dependency. A requested range renders the same frames and samples as
slicing the complete output.

Reuse the asset file gate and caller confinement for every source and
destination. Return compact counts and bounded diagnostics. CLI and MCP
share the operation. Capture, rights, acceptance and external encoding
remain project responsibilities.

## Editing and mastering

Additive film v1 fields. Compile optional camera and overlay `via` keys
(at most 16 strictly increasing interior local frames) between existing
endpoints. Interpolate crop edges, position and opacity using one curve
per track, applied per segment: linear, smoothstep, easeIn or easeOut.
Use integer ratios, nearest with ties up. Check all keys before slicing.
Named `templates` (up to 32) share camera and fade settings. A shot binds
one by exact name instead of supplying those settings. Validate definitions
and require use. No inheritance or recursive expansion.

Optional incoming `wipe` (left or right, at least two frames) reveals
the new base over the preceding shot's final base, frozen without overlays.
Keep length and cue positions. The previous base must exist even for a
slice that needs it. Require disjoint fade and wipe intervals, forbid
fading out into a wipe and prevent chained predecessor dependencies.
Render current overlays above the transition. Charge both inputs and draws.
Review reports a missing outgoing frame separately from incoming source
status and omits thumbnails requiring that frame.

Opt-in `mix` sums the 32 or fewer mono cues in wide integer precision.
Use per-cue gain in thousandths (0–2000, default 1000), nonoverlapping
fade lengths in frames, inclusive sample endpoints and deterministic
rounding. Bound total mixed samples to 24 million. Reject overflow before
publication. Mix full timing before slicing; preserve default PCM bytes.

For PNG masters only, optionally use a separate prior generation and
independently retained expected index digest. Check all current inputs
as for cold rendering. Fingerprint each actual frame's ordered effective
plates, crops, clips, positions, opacity, source pins, canvas and renderer
version. No user-provided filenames from the old index. Reuse only matching
verified bytes; fail on stale index or corrupted reused PNG. Charge up to
512 KiB for the prior index and 1 GiB for prior PNG reads separately.
Regenerate audio and captions; keep counts out of the deterministic index.
The project trusts the original renderer and its retained index digest.

An overlay may use a complete local numbered RGBA8 sequence instead
of one PNG. Validate every frame, equal dimensions, and at most 1,800
overlay image references in total within existing pixel and read caps.
Optional plain text captions (up to 128 ordered disjoint intervals of
240 characters) accompany a PNG master as UTF-8 WebVTT with relative
timestamps clipped to the selected range. No embedded markup. Review
reports text timing; AVI must explicitly disclose omitted sidecar text
or supply it. The project performs any final external mux and acceptance.

## Production and delivery

Opt-in master mode partitions the selected PNG range on absolute frame
boundaries (at most 64 frames per part). Bound total draw work to 32 billion
pixels and assembled output to 8 GiB; retain the 4 billion draw limit per
part. Retain the source, decoded pixel and overlay limits. Assemble one
ordinary numbered master, with one full-range mix and caption clock, in
private staging. Optional checkpoints are separate fresh publications of
complete ranges only; a failed master never becomes visible. Derive part
and frame names internally. Resume only from explicit, independently trusted
part index digests, checking range, renderer, current effective inputs and
payload hashes. Limit checkpoint reads and writes separately to 8 GiB each,
1 GiB per part including its index, charging even on resume. Rebuilding cold
is always possible.

Generate bounded title and effect plates in the presentation backend.
Use bundled fonts, gradient fill, outline and bevel; expose glow, highlight
rings, sweeps and seeded particles on the same position and opacity clock.
An optional shot anchor projects source coordinates through the actual
sampled crop and letterbox. Clip explicitly. Preserve order and include the
evaluated graphics in fingerprints and storyboards. No host fonts or clock.
Named mix tracks group cues with sample-interpolated gain envelopes and
optional shot-relative synchronization. Apply on the full timeline.

Offer machine-readable encoding profiles with numbered frames, dimensions,
rate, audio and caption requirements. Assess independent decoded RGBA8
frames against a separately pinned master (at most 64 pairs per call,
1 GiB and 300 million decoded pixels combined), with explicit scope, timing and
loss metrics. Report pacing, repeated frames, small or short titles and
contrast risks as advisories. Never infer container, rights, mux timing or
artistic acceptance from decoded pixels. Keep external encoding replaceable.

## Artwork and viewing size

A film may define up to 32 named overlay sources: a pinned still, local
sequence or generated graphic. Resolve exact names before slicing. No
nesting, unused names, ambiguous sources or implicit substitutions.
An instance may replace title text. Preserve placement, timing and order.
Validate definitions and each use, retaining per-use resource limits and
effective fingerprints. Expose which overlays use each definition.

Optional decoded review projects up to eight selected frames into a
single vertical strip at one requested width. Do not enlarge. Bound each
view to 640 pixels per side. Compare loss at native resolution. Show local
luma spread in up to eight named screen regions at viewing size, and
projected type size and reading rate for active titles. Use absolute
frames, deterministic box averaging and explicit row offsets. Bind the
strip digest to the report. These indicators only guide human review;
they cannot identify text in footage or certify readability.
