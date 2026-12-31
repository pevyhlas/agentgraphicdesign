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
