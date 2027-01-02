# AGD Agent Authoring Guide

The [experimental prereleases](https://github.com/pevyhlas/agentgraphicdesign/releases)
target .NET 10 Linux x64. Read the installed package version from `agd --version`.
It includes `+<commit>` when revision metadata is available.
See *Unreleased* in the [CHANGELOG](../CHANGELOG.md) and
[still import](native-still-import.md).
Start with `agd --version` and command help, or MCP initialization,
`tools/list` and `get_capabilities`, so recipes match the executable you are using.
[`format.md`](format.md) is the vector format reference.

Development source also provides C# helpers for [components, linked PNGs and
nine-slice backgrounds](production-authoring.md) and [color variants, rendered
contrast and seams](contrast-seams-and-color-variants.md). For an independent
renderer, see the [standalone still producer](../examples/producer-neutral/README.md).

The MCP server serves this guide as `agd://agent-guide`, the format reference as `agd://format`, and the JSON Schema as `agd://schema`, so an MCP client can read them without a checkout.

## Review and cut a film

Start with `agd design guide film` or MCP `design` with `{"action":"guide","target":"film"}`.
The installed `agd-film` Skill and `film.render` capability identify this workflow.
Require `film.edit` for the experimental.11–.13 additions below.
Save the returned `film` object as `edit.film.json`. Supply your own PNGs
beside it and replace each placeholder with a trusted lowercase file SHA-256.
All filenames are relative to the manifest. Use separate fresh output folders.

```sh
agd design film edit.film.json -o review
agd design film edit.film.json --input '{"mode":"frames"}' -o master
agd design film edit.film.json --input '{"mode":"avi","start":5,"count":15}' -o preview
```

For MCP send the same `action`, `source`, `output` and optional `input` as
an object in `request`. Without output, review returns counts and a sample
of up to 32 flagged frames. Open `review/index.html` for the whole ordered
log with exact times in seconds (frame/fps), or `board.png` for the selected
moments. The board approximates the final composition at thumbnail size.
Inspect the full master before approval.

### Timing and sources

Film v1 takes a `width`, `height`, integer `fps` (1–60 dividing 48000),
`shots` in playback order and 1–32 distinct `moments` in absolute, zero-based
frames. Each shot has a unique simple `key` and a positive `length`.
Use `still` for an intentional hold or `frames` for a map from local frame
numbers (`"0"`, `"1"`, …) to `{file,sha256}` pins. Use matching dimensions
within a sequence. Supply non-interlaced RGBA8 PNGs in stored orientation,
including an explicit alpha channel for opaque artwork. Prepare files before pinning.
Keep the producer rate: five frames at 30 fps occupy 5/30 seconds.
Missing captures give an incomplete review (exit 1) with diagnostics.
Production refuses any gap inside the requested range. Changed pins,
invalid input or an interrupted write leave no published folder.

Comparisons use consecutive decoded source RGBA samples including hidden
RGB before camera, fades or artwork. Identical frames are `duplicate`,
then `freeze` from the twelfth consecutive identical frame (`freeze`: 2–1800).
A difference affecting at least `changePercent` of pixels (1–100, default 80)
is `abrupt`. Holds, gaps and shot boundaries reset comparison. Check the
intended action before changing these advisory thresholds.

### Composition and sync

- Cut by starting a new shot. `fadeIn` and `fadeOut` are disjoint lengths
  in frames (zero or at least two), including both black and full endpoints.
  The fades affect the shot below overlays. Optional `camera` moves between
  `from` and `to` rectangles (`x,y,width,height` in source pixels), over
  at least two frames. Keep both inside the source. Edges interpolate to
  nearest pixels. The cropped image fits the black canvas with preserved aspect.
- Export a reusable title card or transparent caption from your design.
  Add the guide's `overlay` to `overlays`. Each layer names a unique `key`,
  pinned `image`, absolute `start`, `length` and destination `x,y,width,height`.
  The image stretches into this box, so use its aspect ratio. Set the film's
  `safe` inset in output pixels (default 0). Optional `to` gives final `x,y,opacity`
  over at least two frames. Positions and byte opacity (default 255) interpolate
  linearly between inclusive endpoints. Layers paint in order using premultiplied
  source-over and linear sampling with mipmaps. Presentation can change pixels.
- Optional `audio` lists unique keyed cues with absolute `start` and pinned
  `sound`. Use canonical 44-byte WAV headers, mono 48 kHz signed 16-bit PCM,
  no extra chunks. Cues start at `start * (48000 / fps)` samples. Gaps are
  silent. Overlapping cues are errors by default. Overrun always fails.
- `frames` writes full-size PNGs with absolute numbers and, when scored,
  `audio.wav`. `avi` writes a Motion JPEG movie at quality 90 (lossy)
  with optional PCM. Both index output hashes and the source digest.
  Use `start` and `count` for iteration; timing stays absolute. Only selected
  base frames and any required wipe predecessor are decoded. All overlay and sound pins are required. Always
  render the complete film to establish full coverage.

### Editing a master

The guide's `editing` object shows individual fields. Put `templates` on the film.
For example `{"reveal":{"fadeIn":8}}` lets several shots use `"template":"reveal"`
in place of local camera and fade settings. Use every definition and match case.
Templates can contain `camera`, `fadeIn` and `fadeOut`. All settings must fit
each use. A shot's incoming `"wipe":{"direction":"right","length":8}` reveals
it from the left over the preceding shot's final base, with current overlays
above both. Use `left` to travel the other way. Allow at least two frames.
Keep both adjoining edges unfaded and finish the wipe before fading out.
If the outgoing base is missing, review names its absolute `missingPriorFrame`
on each affected row and omits that thumbnail. Source counts and comparisons
still describe the incoming footage. Restore the named frame before export.

On `camera` or a moving overlay use `curve` (`linear`, `smoothstep`, quadratic
`easeIn` or `easeOut`) and optional `via`. Each segment restarts the curve.
For example, move a layer from opacity 0 to opacity 0 with
`"via":[{"frame":8,"value":{"x":48,"y":560,"opacity":255}}]` to show it
at frame 8. Use a source rectangle as `value` for a camera. Supply up to
16 strictly increasing interior local frames. Round ties up. For animated
artwork replace the overlay's `image` with `frames` using the shot pin format.
Supply every local frame at the same dimensions.

Set `"mix":true` on the film to overlap cues. Set cue `gain` in thousandths
(0–2000, default 1000), `fadeIn` and `fadeOut` in nonoverlapping whole frames
(default 0). Linear ramps include the silent and full sample endpoints.
Each scaled sample rounds to nearest, ties away from zero. The sum must
fit PCM16 across the full timeline, even for a slice. Lower gain on clipping.
For timed text use e.g. `"captions":[{"start":0,"length":30,"text":"The gate opens."}]`.
List ordered disjoint intervals with 1–240 UTF-16 units of plain text each
(one line; omit controls, `<`, `>` and `&`). Review lists them in `index.json`.
Both modes write a separate UTF-8 `captions.vtt` when captions are present,
clipped and relative to the output, rounded to the nearest millisecond.

For iterative PNG builds retain the successful master report's `revision`
independently. Use a trusted prior generation from the same installation:

```sh
agd design film edit.film.json --input '{"mode":"frames"}' --previous master --expected "$revision" -o next
```

MCP takes `previous` and `expected` on the request. The index hash must match.
Every current source check still runs. For each matching resolved view at the
same absolute frame, AGD verifies and copies the prior PNG. Read `counts.reused`.
Audio and captions always regenerate. A stale index or corrupted reused PNG
stops publication. Omit both options to render cold, including after an upgrade.
Trust the original renderer and saved digest; never take the digest from an
untrusted generation. Allow an extra 512 KiB index and 1 GiB of prior PNG reads.

Additional limits: 32 templates, 1800 overlay image pins, 24 million cue
samples before summation and 128 captions.

Limits: 512 KiB manifest; 64 shots; 1800 frames; 32 overlays; 32 cues;
120 seconds with sound; output up to 1920 per side and 2,073,600 pixels;
input up to 4096 per side and 8,847,360 pixels. One operation reads up to
1 GiB of pinned inputs (32 MiB per read), decodes 1.2 billion base pixels and 16,777,216
overlay pixels, and charges up to four billion drawing pixels for canvases,
sources and destination rectangles. Production writes up to 1 GiB.
Budget separately for reading the manifest and reading back staged outputs
for verification and hashing (up to another 1 GiB in production).
The project owns capture, rights and acceptance.

### Production and delivery

Look for `film.production` and `film.assess` in experimental.14. Use the same
`input` object on the MCP `design` tool with action `film`. For a long cut:

```sh
mkdir parts
agd design film edit.film.json --input '{"mode":"master","profile":"web","checkpoints":"parts"}' -o full
```

`master` streams ranges of up to 64 frames and writes a single PNG master,
mix and WebVTT for the requested interval. Each part keeps the four billion
drawing pixel limit; total drawing is limited to 32 billion. Allow 8 GiB
each for master output and each direction of checkpoint I/O (1 GiB per
checkpoint including index). A separate previous master allows 1 GiB
of PNG reads and a 512 KiB index. Render cold if reuse exceeds this limit.
Source read and
decode limits still apply. Use smaller ranges for high-resolution sequences.

Checkpoints are optional. Supply a separate, existing, empty directory.
Each completed part appears under `part-NNNN`, numbered by absolute first
frame. Store each trusted `index.json` SHA-256 separately (`report.cases`
after success, or record the digest as each part appears in a workspace
you control). After interruption preserve the finished parts. Add
`"resume":{"part-0000":"SAVED_SHA256"}` to `input`, including **all**
finished parts and their own hashes. Use a fresh output. Only exact
range, renderer, fingerprint and PNG hash matches resume. Never trust a
digest obtained from an untrusted cache. For edits use `--previous` with
the expected digest of the complete prior master, and a fresh parts folder.

Use an overlay's `graphic` instead of `image` or `frames`:

```json
{"key":"hero","graphic":{"kind":"title","text":"LIGHT THE WAY","size":48,
 "color":"#FFF5C9","endColor":"#EF9819","outline":3,"bevel":2},
 "start":0,"length":30,"x":64,"y":490,"width":760,"height":120}
```

Titles use bundled bold type, 1–120 printable ASCII characters, size 8–256,
outline and bevel 0–12 pixels. Fit the box explicitly. Other `kind` values
are `ring`, `glow`, `sweep` and `particles` (integer `seed`). Omit `text`.
Use the overlay's opacity, position and `via` keys to animate. For a tracked
highlight, add `"anchor":{"shot":"opening","x":400,"y":250}`. The graphic
center follows this point in source pixels through camera motion. Movement
is relative to the overlay's first position. Stay in the named shot. The
anchor can move graphics outside the safe area; the canvas crops them.

With `mix:true`, put up to 16 named `tracks` on the film, for example
`{"music":{"gain":700,"envelope":[{"frame":24,"gain":300}]}}`.
Add `"track":"music"` to a cue. Each track needs a cue. Gain starts at
the track default (1000 unless set), interpolates in thousandths per
sample from frame zero through up to 32 absolute keys and holds at the end.
An explicit frame-zero key replaces the initial level. Levels 0–2000
multiply the cue gain and fades. A cue with `"shot":"opening"` counts
its `start` from that shot. Its sound can cross cuts.

`delivery.json` describes the `archive` default or `web` target. Encode
externally. For web, use even dimensions, constant frame rate, BT.709,
H.264 4:2:0 and MP4 with AAC mono at 48 kHz when sound is present.
Decode the result externally to opaque RGB8 or RGBA8 PNGs in a separate
directory, using the master's absolute frame filenames. Apply the color
conversion first, then write plain PNGs without embedded color profiles
or `cICP` chunks. For example, for the BT.709 limited-range web target
starting at frame 0, use this FFmpeg filter and output numbering:

```sh
ffmpeg -i movie.mp4 -vf 'scale=in_color_matrix=bt709:in_range=tv:out_range=full,format=rgba,setparams=color_primaries=unknown:color_trc=unknown:colorspace=unknown' -fps_mode passthrough -start_number 0 decoded/frame-%04d.png
```

Keep the master
revision independently. Example for the first 32 frames:

```sh
agd design film edit.film.json --previous full --expected "$revision" \
  --input '{"mode":"assess","decoded":"decoded","start":0,"count":32,"maxError":12}' -o inspection
```

Inspect `assessment.json`. Each 1–64 frame range compares against its
pinned master (1 GiB combined reads, 300 million decoded pixels). A frame
with mean absolute RGB channel error above `maxError` (0–255, default 12)
fails. Repeats within the range, luma span below 32, shots starting here
under ¼ second, titles under 1/24 canvas height or over 16 characters per
second are advisories. This does not inspect the container, prove mux timing,
detect every readability issue or replace viewing at delivery size.

### Shared artwork and viewing size

Look for `film.artwork` and `film.view` in experimental.15. Both extend film v1.
Use `agd design guide film` or MCP `design` with `action:guide,target:film`.
Merge the guide's `shared` example into its `film` example, then replace the
source pins. One definition can supply many overlays:

```json
{
  "artwork":{"heading":{"graphic":{"kind":"title","size":48,"text":"First"}}},
  "overlays":[
    {"key":"intro","use":"heading","start":0,"length":15,"x":48,"y":560,"width":512,"height":96},
    {"key":"next","use":"heading","text":"Second","start":15,"length":15,"x":48,"y":560,"width":512,"height":96}
  ]
}
```

Give each of up to 32 definitions a simple case-sensitive key and exactly
one `graphic`, `image` or complete `frames` sequence. Use every definition.
`use` replaces the inline source. Only title instances may replace `text`;
the default must also be valid. Placement, motion, timing and anchors stay
on each overlay. Sequence lengths must match every use. The normal overlay,
pin and draw limits still apply per use. Check `artworkUses` in the review
`index.json` for consumers in paint order. An edit can reuse unchanged
exposures from a trusted master built with the same renderer.

After encoding and decoding, add `view` to `assess` input. For example:

```sh
agd design film edit.film.json --previous full --expected "$revision" \
  --input '{"mode":"assess","decoded":"decoded","start":0,"count":32,"view":{"width":360,"samples":[5,15,25],"regions":{"label":{"x":48,"y":560,"width":512,"height":96}}}}' -o phone
```

Choose 1–8 strictly increasing absolute frame numbers in the range. Each
view fits 640×640 without enlargement. Height rounds to the nearest pixel
(at least one). Inspect `view.png` at 1:1. The opaque RGB averages include
fractional pixel coverage. `assessment.json` binds the strip by SHA-256;
`view.rows[].top` locates each sample. Up to eight named regions use fixed
film coordinates, projected outward to cover touched pixels within each row.

- `lowRegionContrast`: after trimming 5% of pixels at each luma extreme
  (round down), the remaining spread is under 32 on a 0–255 scale.
- `smallViewTitle`: projected nominal type size below 12 pixels.
- `fastViewTitle`: over 16 characters per second of scheduled title time.

Counts are per sampled region or scheduled title occurrence. A fade,
occlusion or off-screen anchor can shorten actual reading time. Check
opacity and inspect the strip yourself. These hints cannot recognize text
in footage or certify accessibility. Only native RGB error affects the verdict.

## Compare authored layouts

Save separate copies of the reference and current designs. Each tree needs its own
themes, system, exceptions and selected artwork. For a minimal example:

```sh
agd design guide gallery | jq '.design' > before.design.json
agd design guide gallery | jq '.design | .children[0].title = "Recruitment"' > shop.design.json
agd design gallery shop.design.json --compare before.design.json --widths 640,960 \
  --target shop.recruit -o layouts
```

Open `layouts/index.html` offline. The longer title overflows only at 640 px.
Open a PNG at full size, expand **Type and bounds**, and check the title's key.
Shorten the title and compare with the failing copy in a fresh directory to see the repair.
For MCP send the `request` from `design guide gallery` to `design`. Check for
`review.gallery` with `setup`. Use `matrix` for pinned runtime screenshots.

Add `--themes day,night --states default,hover` for eight pairs if both trees
declare those themes and states. Use distinct values, at most eight combinations,
widths 1–4096. Cases sort by ordinal theme, state and increasing width. Omit an
axis to use the current width or theme, or each side's authored states. A target
is a current keyed subtree. Match the relative path and kind under each root.
Focus narrows slot comparisons; full-canvas checks and changed pixel counts remain.

`index.json` v1 binds both input revisions and lists SHA-256 digests of the HTML
and PNGs. The returned revision is the index digest. Compare it with an independently
retained copy. `added`, `continuing` and `resolved` identify active findings by
case, key and rule. An undeclared state leaves a gap for layout and contrast
throughout its subtree. A child’s role changes still count when both themes
cover the child’s own state and check the same property. Framing checks the
selected image directly. Inspect exceptions separately. Changed pixels alone do not fail
a check. Gallery renders use the project's full-precision layout. A detached native
save rounds coordinates to four decimal places, which can change sampled edge pixels.
Type values reflect theme resolution; check font diagnostics for fallback.
Current violations fail. Missing reference designs, unequal canvas heights,
unmatched slots, unavailable layouts and unmeasured checks leave gaps. In the
absence of a failure, a gap returns `incomplete`. Both outcomes export evidence
and return CLI exit 1 or an MCP error with `data`. Invalid requests, missing
required dependencies, damaged pins and existing outputs publish nothing.

Use an existing parent and a fresh output directory. Allow up to 8,388,608 pixels
per image, 32 million combined, 16 MiB per PNG, 2 MiB each for HTML and JSON,
128 MiB total and 512 KiB for the result. MCP counts both structured content and
its text copy, so large reports may need fewer cases. Each side has its own 33,554,432-pixel
contrast probe allowance shared across cases. Use fewer cases for large canvases.

## Review capture matrices

Use `review.matrix` builds for a project that already captures PNGs.
Declare the expected combinations separately from the available files.
For example, save `before/cue.png` and `after/cue.png` at 32 × 32 physical
pixels, then supply their independently recorded lowercase SHA-256 values:

```sh
agd design guide matrix | jq --arg a "$BASE_PIN" --arg b "$CURRENT_PIN" \
  '.matrix | .reference[].sha256 = $a | .actual[].sha256 = $b' > ui.matrix.json
agd design matrix ui.matrix.json -o evidence
```

In MCP, read `agd-matrix` or request `{"action":"guide","target":"matrix"}`
on `design`. Use its `request` with a fresh `output` directory. Omit
`output` or `-o` for a report without files. Capture both sides with the
same scale, framing, fonts and state. AGD does not launch a browser or game.

**Matrix v1.** Strict UTF-8 JSON with `version:1`, `subjects`, `reference`
and `actual`. Each subject has `sizes` (a map of names to integer `width`
and `height`), `themes` and `states` (nonempty arrays of unique names).
Each combination creates one `subject.size.theme.state` key. Use up to
64 ASCII letters, digits, underscores or hyphens per segment, starting with
a letter or underscore, 256 characters total. Case matters. Optional `source`
is a label up to 160 characters for tracing a result.

Each side maps exact keys to `{file,sha256,style?}`. Use relative `.png`
paths under the manifest directory or optional relative `referenceRoot`
and `actualRoot` directories. Use `/` and no links or dot components.
A compatible producer's `subjects` and `captures` maps can supply these
fields. Pin each side separately. Use the project's expected subjects even
when the latest producer dropped a variant.

- Comparison covers every decoded RGBA sample, including hidden RGB.
  No resizing, tolerance or cross-state matching. `changed` lists cases
  with pixel changes. A wrong size or absent pin or file is incomplete.
- A subject can set `rules` with any of `gap` (0–8192 px), `font` (exact
  family, up to 80 characters), `fontSize` (1–8192 px), `weight` (1–1000)
  and `color` (opaque CSS color, compared as normalized sRGB bytes).
  Put the corresponding observed values in each pin's `style`. The guide's
  example assumes a measured gap of 4 px. Supply actual observations or
  remove the rule and example styles. Actual values are checked against
  the rules; reference values are context. These are project observations,
  never inferred from screenshot pixels.
- For transparent artwork, add `analyze` with 1–4 distinct opaque CSS
  grounds (up to 128 characters each). Optionally set a size's `region`
  to `{x,y,width,height}` inside the image, in top-left pixel coordinates.
  Supply all four integers, including any zero coordinates.
  This scopes analysis only. Each percentage counts foreground pixels
  (alpha ≥128) below 3:1 after blending against that ground. Empty and full
  masks have no contrast evidence. Use the transparent cue separately for
  opaque screens. Thin runs, single-pixel gaps and low contrast are labelled
  new, persistent, resolved or uncompared. These are visual prompts. They
  do not certify accessibility or change the verdict.

**Reading results.** Inspect missing cases and changes first. Check `cases`
for the affected fields, measurements, batch and next action. With output,
open `index.html` offline. Toggle overlays on actual images and their 4×
details. Pink marks changed samples. Amber marks the union of weak pixels
across grounds. Scroll the native-size panels; browser zoom and display
scaling affect physical size. Details show up to 160 × 160 pixels around
the first difference, otherwise the first weak pixel or region origin.
Original capture links are byte copies. For PNGs with EXIF metadata the
gallery displays a separate `panel` without EXIF to keep stored coordinates
aligned with masks. The panel counts toward the output budget.
Rendered details are visual aids.
`index.json` includes the manifest digest, cases and gallery file digests.
`report.revision` hashes that index, which depends on whether output was requested.

CLI exits 0 on pass, 1 for a completed negative review (MCP error with
report). Pixel or style differences fail. Missing required evidence gives
`incomplete` when there is no failure. Case counts describe the primary
status. Check `findings` for independent style violations even if the
reference is missing or the wrong size. Both retain requested diagnostics.
Unknown keys, stale hashes, malformed inputs, unsafe paths and exceeded
limits refuse the operation (CLI 2) without publishing. A gallery is never
an accepted baseline. Existing delivery gates still apply.

**Limits.** Manifest 256 KiB; 1–128 cases. Noninterlaced RGB8 or RGBA8
screenshots under the capture profile, up to 8192 per axis, 8,847,360
pixels and 40 MiB each. Process in ordinal key order in up to four automatic
batches of 32 cases or 33,554,432 decoded pixels each, counting both sides.
One pair is decoded at a time. Analysis allows 4,194,304 pixels per region
and 16,777,216 summed region pixels weighted by (1 + ground count) for
both sides. Inputs count each use toward 64 MiB total. Output allows 32 MiB
per file, 64 MiB total, 1 MiB each for HTML and index; the compact report
is capped at 512 KiB. Split larger projects by subject.

## Trace and stage assets

Read `agd design guide workflow` or the `agd-workflow`
Skill. Look for an existing requirements file, workflow and manifest first.
The following example assumes `mark.agd.json` exists in a new project:

```sh
agd design guide workflow > example.json
jq .requirements example.json > requirements.json
jq .workflow example.json > ui.workflow.json
jq .manifest example.json > assets.json
agd design setup requirements.json
agd design trace ui.workflow.json --target ui/mark.png
agd design stage ui.workflow.json --target group:icons -o review
```

Commit requirements alongside your project. Supply `{"version":1,"tool":"agd"}`
and optionally `package` (e.g. `1.0.0-experimental.14`), `revision` (40 lowercase
hex digits) and `requires` (up to 32 distinct capability names). Use independent
pins, strict UTF-8 JSON up to 16 KiB, unique fields, and 1–80 ASCII letters,
digits, dots, underscores or hyphens per name or package. Read `report.cases[0]`
for capabilities, package, Core build revision, `pass` and `problems`. An
unknown revision fails a pin. Mismatches exit 1 or return a completed MCP error.
Verify package hashes separately. Local edits can share a build's revision.

The workflow maps runtime names to outputs in a sibling asset manifest:

```json
{
  "version": 1,
  "manifest": "assets.json",
  "routes": {"ui/mark.png": "generated/mark.png"},
  "groups": {"icons": ["ui/mark.png"]},
  "recipes": {"mark.agd.json": "mark artwork"},
  "baseline": "installed"
}
```

Paths are canonical relative names with `/` separators. Give each route
a unique output. Groups, recipe labels and baseline are optional. `trace`
lists selected routes and, for each source, all its declared outputs. Select
one exact runtime name, `source:mark.agd.json`, `group:icons` or omit the target
for all routes. Trace lists missing sources, external steps (outputs outside
the manifest) and requests for custom fonts (`customFonts` stays visible
even on a missing route). Labels identify recipes; the tool
never runs them. Stage accepts direct routes with present sources and bundled
fonts. It reads only the selected documents. Run `assets check` separately
for complete validation and orphan detection.

Inspect `review/index.json`. Each numbered file maps to a runtime name and
records source identities and output SHA-256. With `baseline:"installed"` the
example compares `installed/ui/mark.png`. Status is `identical`, `different`,
`missing` or `noBaseline`. Missing and different files appear in `changed`.
When both filenames end in `.png`, equal-size images include changed RGBA
pixel counts. Different dimensions are flagged. An invalid expected PNG
stops staging. Mixed formats and other formats compare bytes only.
Each `review-NNN.png` shows
before on the left and after on the right, up to 12 pairs per page. Match
the caption number to the asset filename or use the zero-based row in the
index. Check diagnostics and inspect at actual size before adoption. Passing
means the selection was produced; differences are review evidence.

Use a fresh destination outside baseline and generated trees with an existing
parent. Keep those trees disjoint. Limits: 256 KiB workflow, 512 routes, 128
groups, 512 recipe labels, 1 MiB manifest and 1 MiB index. Existing manifest
limits apply, including 512 source occurrences and 256 members per sprite.
Allow 64 MiB total baseline bytes and 33,554,432 decoded comparison pixels
(up to 4096 × 2160 pixels per PNG by area). Outputs including review files
share 64 MiB. Split large groups.

MCP `design` takes `request`, for example
`{"action":"stage","source":"ui.workflow.json","target":"group:icons","output":"review"}`.
Paths stay inside the server workspace and cannot contain `..` components.
Use `setup`, `trace` or `link` the
same way, passing `expected` for a link. Read the report in `data`.

### Prepare a linked PNG

Verify the producer's delivery separately. For a provided artifact run
`agd assets verify payload/artifact.json -f json` first. Retain the original
generation and approved SHA-256 of the PNG, then run:

```sh
agd design link payload/still.png --expected "$pin" --target icons.mark -o candidate
```

With any producer, supply a non-interlaced RGBA8 PNG accepted by the strict
linked-image profile, optionally carrying one full-precision `sBIT`. The
copy strips only that chunk. Limit the input to 4,194,304 pixels and the
strict copy to 1,000,000 bytes. AGD verifies the pin, reopens the strict copy
and checks every stored sample, including hidden RGB. Inspect `image.png`,
`design.assets.json` and `provenance.json` in the fresh directory. The record
describes the transformation only. Review rights, appearance and provenance
before merging the proposed entry into your project with the correct relative
file path. Existing pins and originals stay untouched.

## Production workflows

Start with `agd design guide index` or MCP `design` with
`{"request":{"action":"guide","target":"index"}}`. Pick one topic. Builds
before experimental.3 lack project and capture actions; check the version first.

| Task | Topic | First check |
|---|---|---|
| Change an existing family | `project` | Inspect its `.project.json`, then query impact. |
| Diagnose a screenshot regression | `capture` | Pair equal-size captures before adjusting tolerances. |
| Review responsive pages | `web` | Match viewport, theme, scale and text zoom. Requires experimental.4. |
| Compose PNG layers, build responsive images or compare sets | `delivery` | [Verify the source and pin its bytes](delivery.md). Requires experimental.4. |
| Inspect delivered PNGs at several sizes | `delivery` | Use `gallery` and `analyze` for [offline review](delivery.md#inspect-final-pngs-offline-experimental5). Requires experimental.5. |
| Start a screen or change one label | `compose`, `revise` | Inspect the target and use the returned design revision. |
| Evaluate design intent | `theme-review`, `visual-review` | Test states and inspect the first finding. |
| Edit artwork or linked frames | `sprites` | Inspect cel references before changing a shared cel. |

### Share artwork across designs

Require `artwork.library` (experimental.16). Run `agd design guide project` for
`library` and `replacement` examples. Save `library` as `design.assets.json`
beside the designs. Replace placeholder hashes with reviewed PNG SHA-256 values.
Set `"icon":"icons.mark"` on a card in each design that uses this artwork.

Each entry has a default pin and optionally a `themes` object with up to eight
complete pins. A `night` case uses `themes.night` when present. Other themes
without overrides use the default. Missing or damaged selected images stop
compilation. All files are relative to the library directory. Keep the map
within 64 KiB. Add or remove slots directly in the file.

```bash
agd design inspect ui.project.json | jq '.report.cases[].uses'
agd design impact ui.project.json --target pin:design.assets.json:icons.mark:theme:night
rev=$(agd design inspect design.assets.json --target icons.mark --themes night | jq -er .report.revision)
pin=$(cat replacement.json)
agd design preview design.assets.json --target icons.mark --themes night --expected "$rev" --input "$pin" |
  jq -er .thumbnail | base64 -d > candidate.png
```

Inspect lists declarations even when the previous image is unavailable. Use a
reviewed complete pin as `replacement.json`. Preview checks the digest, dimensions,
visible pixels and declared transparent border, returning a thumbnail up to 512 px.
Review the original at full size and check provenance independently. To save:

```bash
agd design edit design.assets.json --target icons.mark --themes night --expected "$rev" --input "$pin"
```

On MCP `design`, pass `themes:["night"]`, `input` as an object, and the same
`target` and `expected`. Omit `themes` throughout for the default, whose exact
impact selector ends in `:default` instead of `:theme:night`. For a nested map
use its project-relative path after `pin:`. `assets.icons.mark` remains a broad
prefix query across libraries. Use project impact before replacing media. Keep
both PNGs available until consumers have been checked.

Only the selected pin changes. Any map edit expires library and dependent design
revisions. Inspect again after a conflict. Test all affected themes, then compare
the incremental build with a cold build. Older tools reject `themes`.

### Build a project

For an existing project, skip the setup. In a fresh directory this creates a
shop using shared `notice` components, two states and two resolutions:

```sh
agd design guide project > example.json
jq .project example.json > ui.project.json
jq .design example.json > shop.design.json
jq .system example.json > common.system.json
jq .theme example.json > night.theme.json
agd design inspect ui.project.json | jq '.report.cases[0]'
agd design impact ui.project.json --target components.notice | jq '.report.total'  # 4
agd design test shop.design.json --states default,hover
agd design build ui.project.json -o first > first.receipt.json
pin=$(jq -er .report.revision first.receipt.json)
```

Keep that receipt separate from `first`. The build revision is the SHA-256
of `index.json`. For example, change only the hovered background:

```sh
jq '.roles["card.hover"].background = "ink.muted"' night.theme.json > revised.json
mv revised.json night.theme.json
agd design impact ui.project.json --target card.hover | jq '.report.total'  # 2
agd design diff ui.project.json --previous first --expected "$pin" | jq .report.counts
agd design build ui.project.json --previous first --expected "$pin" -o next > next.receipt.json
agd design build ui.project.json --target controls.shop.hover -o preview
agd design build ui.project.json -o cold > cold.receipt.json
cmp cold/index.json next/index.json
```

From experimental.4 expect `changed: 2` and `unchanged: 2` from diff, then
`changed: 2` and `reused: 2` from build. Experimental.3 rebuilds all four.
File impact answers which outputs use the theme; pinned diff compares the
effective bindings after overrides and color aliases resolve. A changed
binding can still yield identical pixels. New producers rebuild on first use.
Unused valid tokens leave PNGs reusable; invalid tokens still block expansion.

Run `agd design test shop.design.json --states default,hover` again. The
deliberately light hover background fails contrast. Restore the original
theme with `jq .theme example.json > night.theme.json` and retest. Always
inspect a design again after editing the theme to refresh the edit revision.
For MCP send `{"action":"build","source":"ui.project.json","previous":"first","expected":"<saved digest>","output":"next"}`
inside `request`. Read the report directly on MCP; the CLI wraps it in `report`.

- `system:"common"` loads sibling `common.system.json`. Edit shared defaults
  there, then inspect again. Local and shared definitions cannot share a name.
  Keep local instance overrides in the design. Impact accepts exact dependencies
  such as `ink.primary`, `common.system.json`, `components.notice`, pinned PNG
  paths or their dot-separated prefixes. Keys are case-sensitive. Use the
  project-relative path with `/` for nested files, e.g. `ui/common.system.json`.
  Starting with experimental.5, changing another image's pin or a shared default
  hidden by an override can leave a product reusable. Run pinned `diff` to see
  which products change. Inspect again before editing any affected design.
- A family combines `subjects` (name → relative source), named `variants`
  and integer `scales` (1–4). Semantic variants accept `theme` and `state`.
  For upgrades use e.g. `"level2":{"sources":{"shop":"larger.agd.json"}}`
  to replace specific subjects. Standalone native documents have fixed styling.
  `slice` is optional `[left,top,right,bottom]` at 1x. Scaled margins must
  leave a positive center. Runtime names are `family.subject.variant.2x.png`.
- Use `--target controls.shop` for a subset in a **new** directory. Its
  index covers that subset only. Diff reports added, removed, changed,
  unchanged and damaged entries. A missing or altered PNG for an otherwise
  unchanged target fails diff (CLI exit 1, MCP `isError`); read the `damaged`
  rows and rebuild into a fresh directory to repair. If the index changed,
  build cold by omitting both previous and expected. Never derive the trusted
  digest from the suspect directory. Keep source and previous generations
  quiescent during the command. No hidden cache or automatic deletion.
- Choose an output directory such as `exports`. The suffixes `.lock`,
  `.exceptions.json` and `.theme.json` are reserved for edits and inputs.
  If expansion refuses a target, fix the
  named source first: check text bounds and bundled glyphs with `design check`,
  or replace unknown native nodes and clear native validation warnings.
  These checks also apply before reuse.
- Limits: 256 KiB project, 64 KiB system, 128 families, 512 unique outputs,
  8,388,608 pixels per output and 33,554,432 selected pixels. A build uses
  bundled fonts. Keep `assets build` for existing manifests and non-PNG formats.

### Compare runtime captures

Supply top-left-origin, unscaled, noninterlaced RGBA8 PNGs. Experimental.4
also accepts opaque RGB8 screenshots. Use an approved
runtime capture as reference. This example uses the two generations above:

```sh
rules=$(agd design guide capture | jq -c .input)
agd design capture next/controls.shop.hover.1x.png \
  --compare first/controls.shop.hover.1x.png --input "$rules" --preview > delta.json
# Exit 1 for the intentional difference. Exit 2 means invalid input.
jq '.report.cases[] | {target,severity,delta,correction}' delta.json
jq -r .thumbnail delta.json | base64 -d > crop.png
```

Without input the entire screen is checked. Supply 1–64 named `regions`
with `rect:{x,y,width,height}`. `tolerance` is the maximum allowed absolute
channel difference (0–255). `allow` per region counts pixels above that
difference. Both default to zero. Optional paired `design` and `runtime`
objects on a region have `bounds`, `icon` (rectangles), `gap` and `border`
in pixels. Geometry differences fail independently. Preview shows the top
left up to 512×512 of the selected region or first failing region.
Use `--target shop.first` to choose the crop; all regions still count.
Check the state, viewport and theme, correct the source and recapture.
Readability, character and cohesion still require visual judgment.

### Review a website

Run `agd design guide web`. Capture the page with your existing browser tools.
Pair each reference with a candidate at the same viewport, device pixel ratio,
text zoom, theme, loaded fonts and interaction state. Disable animations and
freeze variable content before capture. Compare phone, desktop, dark mode and
enlarged text as separate pairs. AGD reads local files; it never opens a URL.

```sh
agd design capture actual.png --compare approved.png --preview > review.json
jq '.report.cases[] | {target,severity,delta,correction}' review.json
```

In MCP, take `.request` from the web topic and send it as the `request` of
`design`. With a 2× capture, a 100 CSS pixel span covers 200 image pixels.
Use image coordinates for regions. RGB becomes opaque; a transparency key,
palette or interlacing requires a fresh RGB8 or RGBA8 export. On a dimension
mismatch, check wrapping and page height before recapturing. For long pages,
capture matching sections within the [pixel limits](runtime-review.md#limits-and-host-evidence).

Use the browser to check keyboard access, overflow, network requests and
responsive image selection. For example, check that a hidden illustration
isn't downloaded on a narrow phone. Use [delivery recipes](delivery.md) for
responsive PNG sources, `assets build` for vector-to-WebP variants,
`web-icon` for SVG icons and `social-1200x630` for a share image canvas.

The CLI and MCP `design` tool share one request vocabulary. Run `agd design guide`
or send `{"request":{"action":"guide"}}` to see the installed examples.

### Card definitions and reference review

```json
{"version":1,"theme":"night","canvas":[720,240],"row":"market",
 "components":{"offer":{"defaults":{"gap":"space.sm","titleType":"type.heading"},
   "variants":{"compact":{"padding":"space.sm"}}}},
 "children":[{"card":"first","use":"offer","title":"Recruit","body":"Add a scout"},
             {"card":"next","use":"offer","title":"Rescue","variant":"compact"}]}
```

`use` binds a card to one of up to 32 design-local definitions. `title` is required;
`body` and `icon` are optional. Choose one of up to 16 style variants. Local overrides
win over variant, defaults and theme in that order. State selects theme roles. Use
`titleType`, `titleColor`, `bodyType`, `bodyColor`, `gap`, `padding`, `radius`, `background`
as token references. Theme deviations remain visible. Inspect `market.next.title` or
query `uses` for `components.offer`. Preview a shared change with the current `expected`
revision and `edits:[{"target":"components.offer","set":{"defaults":{"gap":"space.md"}}}]`.
This replaces the whole defaults object. `changed` includes dependent instances.

`agd design review market.design.json --compare approved.design.json --preview`
compares equal relative keys under each screen root. Use like-sized reference screens.
Reports include effective type, color, spacing, bounds drift over one pixel, sibling
overlaps and missing matches. A title no larger than body text needs hierarchy review.
Unmatched evidence is incomplete. Reference screens provide comparison data; their
own validity must be checked separately. For a crop use `--target market.next.title`
with `preview` or `review --preview`. Artistic approval remains with the reviewer.
MCP rechecks source, pins and dependencies before reusing evaluations or previews.
Compare with a fresh CLI process for a cold run.

### Layered procedural artwork and sprites

```sh
agd design guide | jq '.artwork' > badge.art.json
agd design export badge.art.json -o badge-output
agd design guide | jq '.sprite' > pulse.sprite.json
agd design inspect pulse.sprite.json
agd design onion pulse.sprite.json --target idle.c
agd design export pulse.sprite.json --target idle -o pulse-output
agd assets verify pulse-output/payload/artifact.json -f json
```

Both sources are independent v1 JSON files. Artwork has `key`, `width`, `height`
(1–1024), and 1–16 layers in bottom-to-top order. Each layer has `key`, `shape`
(`rect`, `ellipse`, `diamond`, `brush`), `rect:[x,y,width,height]` and `color` in
`#RRGGBBAA`. A brush takes 1–256 XY offset pairs in `points`, stamping an ellipse.
Stamps union within a layer. Move or resize with `rect`; constrain painting with
`selection` in the same coordinates. Optional `visible`, `opacity` (0–1 to six decimals)
and `filter` (`none`, `invert`, `grayscale`) preserve the original color. Painting clips
to the canvas. Layers composite in linear light with native Q24 evaluation.

Sprite `cels` embed 1–64 equally sized artworks. `clips` (1–32) each name a direction,
variant and `loop` boolean. Reusing the cel key links exposures. Frame `ticks` are
positive integers at `ticksPerSecond` (1–1000000). `pivot` and optional named
`sockets` use integer XY edge coordinates. Use lowercase keys beginning with a letter.
Up to 64 frames per clip, 256 total, 4,194,304 sheet pixels and 32 million combined
layer and stamp pixels. The original and edited source must each fit in 256 KiB,
including whitespace. On a source `RESOURCE_LIMIT`, reduce the file or replacement.
Preview defaults to the first clip.
Select `clip.frame` for one still. `onion` overlays that exposure on a 30% previous cel.

Use `create` with `input` for a new file. For `edit` or trial `preview`, send `expected`
from inspection and `input` containing 1–32 keyed replacements. Use `layer` at `cel.layer`,
`frame` at `clip.frame`, `cel` at a cel key or `clip` at a clip key. Replace with the same
key. Example: `[{"target":"idle.b","frame":{"key":"b","cel":"bright","ticks":12,"pivot":[24,24]}}]`.
The report's first case shows previous ticks, changed pixels and sheet coordinates.
Save replaces only the named objects. Submit non-overlapping replacements.
Export requires a fresh directory outside reserved `.lock` paths; `map.json` retains
socket and timeline data alongside `sheet.png` and the verified `payload` directory.
Keep the editable source separately. Verification checks bytes and decoded samples;
it grants no provenance or admission status.

### Animate shared illustrations

Execution requires Linux x64. `setup` checks the build feature `motion.illustrations`;
on MCP check `get_capabilities` → `domains.sharedIllustrations` for host support.
Read `agd design guide motion` or the `agd-motion` Skill. Experimental.18 adds optional fields to both v1 formats.
Older strict readers reject sources that use them.

```sh
agd design guide motion > example.json
jq '.sprite' example.json > signal.sprite.json
jq '.sprite.illustrations[0]' example.json > mark.art.json
rev=$(agd design inspect signal.sprite.json | jq -r '.report.revision')
batch=$(jq -c '.input' example.json)
agd design preview signal.sprite.json --expected "$rev" --input "$batch" | jq '.report.cases[0].timeline'
agd design edit signal.sprite.json --expected "$rev" --input "$batch"
agd design export signal.sprite.json --target idle -o signal-output
agd assets verify signal-output/payload/artifact.json -f json
```

In the example, `rest` and `active` share `mark`. Exposures `a` and `c` both
use `rest`. Only `b` changes pixels. Its duration changes from 6 to 11 ticks,
so `c` starts at 26 instead of 21. Compare `previousTick`, `previousTicks`,
`previousCel`, `previousPivot` and `previousSockets` by frame key. Unavailable
fields are `null` on CLI and omitted on MCP. In a trial, unavailable `previousTicks`
means no matching frame. Unavailable `pixelsChanged` means no comparable image,
including a change of canvas size. Zero means identical pixels. `removed` lists deleted
frame keys in the selected clip. Check `cases[0].cels[].uses` across all clips;
preview each affected clip separately for measured changes.

- A sprite can hold up to 64 uniquely keyed `illustrations`. Each is a standalone
  artwork. A cel's `base:{"key":"mark","offset":[-2,1]}` places the flattened
  result under 0–15 local layers. Its origin moves two pixels left and one down.
  Offsets are integers in ±2048. Clip to the cel. No nested references. Edit
  `illustrations.mark` with `illustration` set to the whole replacement. The
  extracted `mark.art.json` is an independent copy.
- Stills, definitions and cels accept up to 16 ordered `adjustments` with unique
  keys. An adjustment filters the finished straight RGBA8 composite before reuse.
  Use `rect:[x,y,width,height]` with integer origins in ±2048 and sizes 1–2048.
  Include the left and top edges, exclude right and bottom and clip to the canvas.
  `invert` maps each visible channel to 255 minus its value. `grayscale` uses
  `floor((54R + 183G + 19B + 128) / 256)`. Alpha and fully transparent pixels
  stay unchanged. Set `visible:false` to disable a step. Replace an existing step
  with `adjustment` at `active.adjustments.stripe` or `mark.adjustments.stripe`
  on a still. To add or remove steps replace the whole `cel` (also for a still)
  or `illustration` with the same key.
- The pixel budget counts each definition once and a full destination canvas per
  placement and adjustment, even for unused or hidden content. On a pixel budget
  `RESOURCE_LIMIT`, reduce dimensions or work across the whole source. Reports are capped
  at 512 KiB before writes, including both MCP text copies. Thumbnails are bounded
  separately. On report `RESOURCE_LIMIT`, nothing was saved. For sprite edits retry
  with `--target idle.c` (MCP `target:"idle.c"`) to narrow the timeline. **The full
  batch still applies.** If the report remains too large, simplify the source.
  On export a frame target produces a still; select the clip for animation.

## Semantic authoring

Use `design` for a layout that needs repeated edits. Keep `shop.design.json` in
the project. The compiler measures the text and places the children, then uses
the existing vector engine. `export` creates a detached `.agd.json` snapshot.
Changes to that snapshot stay there. Native authoring remains available.
Exports with the same root key share a document ID. Reopen coexisting snapshots
by file path. For ID-based lookup, keep one snapshot per root key in each store.

```sh
agd design guide | jq -c .example > shop.design.json
agd design schema > design.schema.json
agd design inspect shop.design.json --target shop.rescue.title > before.json
agd design edit shop.design.json --expected "$(jq -r .report.revision before.json)" \
  --edits '[{"target":"shop.rescue.title","set":{"text":"Rescue party"}}]' --preview > after.json
agd design uses shop.design.json --target type.heading
agd design test shop.design.json --widths 720,960 --preview > comparison.json
agd design check shop.design.json
agd design export shop.design.json -o snapshot.agd.json
```

MCP `design` accepts one `request` object. Start with `{"action":"guide"}`.
Send `{"action":"create","source":"shop.design.json","input":…}` with the
example object in `input` (CLI: `--input` with JSON). Inspect, then submit:

```json
{"request":{"action":"edit","source":"shop.design.json","expected":"<revision>",
 "edits":[{"target":"shop.rescue.title","set":{"text":"Rescue party"}}],"preview":true}}
```

`preview` as an action runs a trial without writing. `preview:true` attaches a
PNG to another result. CLI returns `report` and base64 `thumbnail`; MCP returns
the report in `data` and image content separately. Reinspect on a stale revision.
Check `changed`, `reflowed`, `added` and `resolved` before accepting the result.
`create`, `edit`, `export` and [gallery](#compare-authored-layouts) write files.
Use a fresh output name for exports. A completed gallery writes evidence to a
fresh directory even if its verdict is `fail` or `incomplete`.

Version 1 uses strict UTF-8 JSON, 256 KiB, at most 128 expanded elements and
32 edits. Use `canvas:[width,height]` in pixels (1–4096 per side). Use unique
case-sensitive sibling keys: ASCII letter or underscore, then letters, digits,
hyphens or underscores; 64 characters per segment, 256 per reference. Dots
separate segments. Reordering or translating copy keeps the key intact.
`row` and `column` split space equally between `children`. `card` has a required
`title`, optional `body` and `icon`. Standalone `text` uses `value`; `image`
uses `asset`. `set.text` changes copy, `set.asset` selects a pin, `set.type`
and `set.color` override card text tokens, `set.inherit:true` restores defaults.

The bundled `night` theme can be saved from `guide.theme` as `night.theme.json`.
Other themes use `<name>.theme.json` beside the design. Define `colors` as
`#RRGGBB` or `{alias}`, `type` with family, size, weight and optional lineHeight,
and `spacing` in whole pixels. Bind them in `roles` (`row`, `column`, `card`,
`card.title`, `card.body`, `text`). Unknown role paths are rejected.
Use bundled Inter 400 or 700. A state-specific role such as `card.title.active`
declares a state; other roles inherit their base settings. Omitted matrix states
retain the source states. Unknown states report incomplete evidence.

`check --compare other.design.json` compares distinct root keys under the same
theme revision. `test` accepts `widths`, `themes` and `states` arrays (CLI: CSV)
up to eight combinations. Review the smallest failing width for each state and
theme in `cases`. Use `--preview` for a labelled sheet. Theme gates fail on
violations and report incomplete when required evidence is missing, including
exhausted contrast probes. Both return non-success with the report. Machine
checks cover role bindings, layout, font resolution, framing and rendered text
contrast against a white ground (4.5:1). Judge hierarchy and artistic fit yourself.
For an intentional exception put an array of objects with `design` (root key),
`target`, `rule`, `themeRevision` and `reason` in `shop.design.json.exceptions.json`.
Unused or expired exceptions fail the check.

Keep supplied artwork in `design.assets.json`, for example
`{"icons.shield":{"file":"shield.png","sha256":"<64 hex digits>","width":256,"height":256,"border":1,"provenance":"review/selection.json"}}`.
Use project-relative PNGs and a reviewed provenance reference. Replace the pin
after reviewing a new still. Decoding and framing checks do not verify provenance.
No producer executes in AGD.

The MCP SDK negotiates versions by default. When the Skills extension is
advertised, `skills/list` offers `agd-compose`, `agd-revise`, `agd-theme-review`,
`agd-visual-review`, `agd-sprites`, `agd-motion`, `agd-project`, `agd-capture`, `agd-web`, `agd-delivery`, `agd-workflow`, `agd-matrix`, `agd-gallery` and `agd-film`.
`agd design guide index` lists available topics offline.

## Current Tools and Target

AGD is a headless vector scene-graph engine. A design is a `.agd.json` file: a canvas, a root frame, a tree of typed nodes (rectangle, ellipse, path, text, line, polygon, image, group, frame), optional design tokens. You author or edit that JSON, then validate and export it to SVG or to PNG/JPEG/WebP through SkiaSharp. The CLI `agd` and the MCP server `agd-mcp` share `IDocumentEngine` for document operations; provided-artifact preflight and verification use separate shared Core services without a document store.

AGD targets a full agent-native graphics editor, with proposed vector, raster/pixel,
sprite-animation and tile domains. CLI/MCP are primary; a later UI shares their
contracts. Production workflows and supported recipes use .NET/C#, not Python.
See the [architecture](../specs/architecture.md) and planned requirements in the
[product spec](../specs/product.md).
That target is not an executable capability claim.

Optional [Blender interoperability](../specs/architecture/why-it-works.md#external-producers-instead-of-hosted-blender-r-11-c-07)
is also a design target, not an installed tool. Provided artifacts and native editing
remain separate from gated external production; do not invent Blender commands or
assume permission to launch an executable or generate a Python bridge.

The current tools have these limits:

- **Art direction stays with you.** Supply the hierarchy and copy or author individual shapes; the engine validates, composes and renders deterministically.
- **Native layered still-pixel authoring is implemented.** The separate `agd pixels`
  commands and ten native MCP tools in development source edit flat RGBA8 layers and coverage masks with
  guarded snapshots. See the complete recipe below. Procedural brushes and layer transforms
  use `.art.json`. See [preserved still import](native-still-import.md); vector `image` nodes retain
  their bounded embedded-image/path-placeholder rendering contract.
- **Animated sprites** use [`.sprite.json` clips and linked cels](#layered-procedural-artwork-and-sprites) on Linux x64. Vector frames are spatial containers and native pixel files are stills. Tile-connectivity authoring remains planned.

## The loop

Author in small, checkable steps: create, add or update, validate, look at a render, export.

```sh
agd create ic-power --template web-icon-32 -o ic-power.agd.json
agd add ic-power.agd.json path -n bolt --fill "#000000" \
    --path-data "M18 2 L8 16 L14 16 L10 30 L24 14 L17 14 L22 2 Z"
agd validate ic-power.agd.json --profile web-icon --strict
agd export ic-power.agd.json -t png -s 4 -o ic-power@4x.png    # look at it
agd inspect ic-power.agd.json --tree
agd export ic-power.agd.json --profile web-icon --strict -o ic-power.svg
```

The same loop over MCP is `create_document` (optional `template`), `add_node` / `update_node`, `validate_document`, `render_preview` (inline PNG), `list_nodes` or `get_document_json`, then `export_document`.

For layouts, prefer one `apply_patch` containing complete subtrees, then shared
alignment/distribution helpers rather than one tool call per shape. The tested
[three-column card recipe](mcp-card-recipe.md) uses exactly five tool calls:
create, patch, align, distribute, lint. Preview/export are subsequent review and
delivery steps; the counted exercise assumes known schemas and no retries.

Useful habits:

- `-f json` on any CLI command returns a machine-readable envelope (`{ "ok": true, "data": ... }` or `{ "ok": false, "error": { "code", "message" } }`); the MCP tools always return that envelope.
- `agd validate` first, `--strict` before export. Profile exports (`--profile web-icon`) validate before writing and refuse on errors; `--strict` also refuses on warnings.
- Render early. A 4x PNG (`-s 4`) of a 32 px icon is 128 px, large enough to judge the silhouette and small enough to keep in context.
- Lint before you ship. `agd lint <doc>` (MCP `lint_document`) reports advisory findings — low text contrast (`LINT001`), hairline strokes (`LINT002`), off-grid icon geometry (`LINT003`), content outside the canvas (`LINT004`), unused tokens (`LINT005`), invisible content (`LINT006`), and symbol-readiness for `currentColor` icons (`LINT007`). It never blocks export; add `--profile web-icon` for icons, and `--fail-on warning` to make a script stop. `agd contact-sheet <files…> -o sheet.png` tiles several documents into one PNG for a quick side-by-side.
- Export one node on its own with `agd export <doc> --node <ID>` (MCP `export_document` with `nodeId`). It emits the subtree rooted at that node as a standalone SVG or raster image cropped to the node's own bounds and drawn in isolation — ancestor transforms and clipping are not applied — so an icon or component authored inside a larger scene comes out as its own file without editing the tree. It honours `--scale`, `--background` and the raster font policy, but not `--symbol`/`--width`/`--height` (the size is intrinsic); a node with no visible bounds fails with `NODE_NO_BOUNDS`.
- Hand-editing the JSON is fine and often faster for geometry. Run `agd validate` after every hand edit; the loader rejects malformed trees before any command runs.
- For committed asset sets, declare one [asset manifest](asset-pipeline.md), then use `agd assets build` and `agd assets check` instead of writing per-project export, recolouring, sprite, and drift-check loops. These commands are included in published 0.3.0 and remain CLI-only batch workflows; the separate `assets preflight` and `assets verify` commands have MCP counterparts. It supports .NET 10 Linux x64 only; see the [CHANGELOG](../CHANGELOG.md).
- Frames do not paint backgrounds: add a rectangle behind the frame's content. Contrast checks skip unsupported backgrounds, including gradients and shared translucent compositing groups; no findings is not proof of visual quality or accessibility.

## Provided-artifact preflight

Published 0.3.0 includes the read-only provided-artifact preflight and managed
verification checks (R-07 in `specs/product/requirements.md`). Full admission remains future scope;
development source adds a separately qualified [managed-local native still import](native-still-import.md):

```sh
agd assets preflight artwork/hero/descriptor.json -f json
agd assets verify artwork/hero/descriptor.json -f json
agd assets verify --help
```

MCP: `preflight_artifact` or `verify_artifact`, each with
`{"descriptorPath":"artwork/hero/descriptor.json"}` and marked read-only.
The descriptor is not a vector document or an asset-build manifest. Use a dedicated
tracked bundle such as `artwork/hero/descriptor.json` plus declared
`artwork/hero/frames/*.png`, not this repository's ignored `artifacts/` directory.
Only that descriptor, declared PNGs and necessary directories are allowed; extra
files, hidden sidecars or unused directories fail. The [bundle example and literal
payload fixture](provided-artifacts.md#bundle-layout-and-example) show the layout
and a real small PNG claim without inventing a production descriptor.

Preflight checks exact inventory, bounded reads, claimed length and actual SHA-256,
then CRCs and narrow PNG structure on the same captured bytes. Success reports
`verification: "encoded-integrity-and-png-structure"` and
`pngPolicy: "agd.png-rgba8-structure.v1"`, always with `pixelsDecoded: false`,
`admitted: false`, `provenanceVerified: false`. IDAT is opaque: invalid compressed
data with valid outer CRCs/hash can pass. Unsupported legal PNG variants are
rejected, not converted. This is not full PNG decodability validation or admission;
the unchanged `metadataDigest` is not a verified artifact identity.

Choose `assets verify <DESCRIPTOR> [-f text|json]` / `verify_artifact(descriptorPath)`
when exact decoded samples are needed. The separate `ArtifactVerification.CheckAsync`
Core service checks hash, CRC/structure and decoding on the same private captured
bytes, once per unique file. Original managed C# validates the complete zlib/DEFLATE
stream (headers, advertised window/history, checksum, final termination, no trailing
bytes or second member) and all row filters 0..4. SHA-256 covers raw RGBA8 rows,
without premultiplication, hidden-RGB clearing or color conversion. For example,
matching-CRC/hash IDAT containing reserved DEFLATE block type bytes
`78 01 07 00 00 00 00` passes preflight but fails verification with
`ARTIFACT_PNG_INVALID`; no partial success is returned.

Verification reports the eight flat metadata facts from preflight plus unique
`files` records (`fileSha256`, `rgbaSha256`), sorted ordinally by encoded hash.
It always includes `verification: "decoded-rgba8"`,
`decoderProfile: "agd.png-rgba8-managed.v1"`, `execution: "managed-in-process"`,
`pixelsDecoded: true`, `admitted: false`, `provenanceVerified: false`. These are raw
sample observations under explicit dimensions/profile, not artifact-set identity,
payload preservation, rights/quality approval or chosen-result authority.

Verification permits one active call per host and immediately rejects competitors
with `ARTIFACT_VERIFY_BUSY`, without queuing. The whole Core call has a 60-second
**cooperative** deadline and a 65,536-DEFLATE-block limit per unique PNG; exhaustion
uses `RESOURCE_LIMIT`. Existing 1 MiB metadata, 64 MiB encoded-file, 256 MiB aggregate
and canvas/inventory bounds remain. A 32 KiB history, two at-most-32-KiB sample rows
and bounded Huffman storage avoid full-image decode buffers. These are work/storage
bounds, not process-RSS limits, hard termination or an OS sandbox. See the
[verification reference](provided-artifacts.md#decoded-sample-verification).

Pause producers and Git writers for the whole call. The trusted, quiescent local
filesystem boundary reuses existing .NET 10 Linux x64 inspection qualification;
Windows is not newly qualified and other Unix configurations fail closed.
Checks/open are not an atomic snapshot or hostile replacement-safe confinement.
The report describes captured bytes, not continued path validity or a durable
receipt. Preserve required/nonreproducible payloads yourself, even if generated;
a hash or recipe is insufficient. AGD does not operate Git or edit `.gitignore`.
See the [Git workflow](git-workflow.md).

Neither operation adds jobs, selection/SQLite store, cache, receipts, source writes,
sealing, payload preservation, native import, new dependencies/formats or new MCP
resources; metadata APIs remain pure. New AGD code is MIT, with no external package,
native codec or copyleft host tool added. The existing MIT-compatible permissive
dependency policy is unchanged. Reads can update access times, but not contents or mtimes.
Limits and [error codes](provided-artifacts.md#result-and-errors) are separate from
document validation: CLI exits `0` on success, `4` for invalid arguments/format/version,
`1` for other preflight/verification failures, `130` for cancellation, never asset-drift exit `6`.

## Document model cheat-sheet

The full reference is [`format.md`](format.md). What matters day to day:

**Top level**

| Field | Notes |
|-------|-------|
| `version` | Always `1`. |
| `id` | Document GUID; must differ from the root node id (`DOC006`). |
| `name` | Non-empty. Used as the SVG symbol id by `agd sprite`, so keep it a valid id (letter first; letters, digits, `-`, `_`). |
| `revn` | Revision, starts at `1`; the engine increments it on every mutation. |
| `canvas` | `width`, `height` (> 0), optional `background` color. Omit `background` for transparency. |
| `root` | A `frame` whose `width`/`height` should equal the canvas. `clipContent: true` clips children to the frame. |
| `tokens` | Optional `colors` and `typography` maps. |

**Coordinates.** Origin is the top-left corner, y grows downward, units are canvas pixels. A node's `transform.x`/`transform.y` translate it relative to its parent; `rotation` is degrees; `scaleX`/`scaleY` default to `1`.

**Node types and the fields that matter**

| `type` | Geometry fields | Notes |
|--------|-----------------|-------|
| `frame` | `width`, `height`, `clipContent`, `children` | Container with bounds; the root is always a frame. |
| `group` | `children` | Container without bounds; use it to move or name a cluster. |
| `rectangle` | `width`, `height`, `cornerRadius` | Positioned by `transform.x`/`y` (top-left corner). |
| `ellipse` | `width`, `height` | Bounding box, so a circle is `width == height`. |
| `path` | `d` | SVG path data; overlapping subpaths follow `style.fillRule`. See the path tips below. |
| `line` | `x1`, `y1`, `x2`, `y2` | Needs a stroke to be visible. |
| `polygon` | `points` (`[{x,y}, ...]`), `closed` | `closed: false` renders a polyline; self-intersections follow `style.fillRule`. |
| `text` | `text`, `fontFamily`, `fontSize`, `fontWeight`, `typographyTokenRef` | Raster output shapes with fonts available on the rendering host; SVG output depends on the viewer's fonts. |
| `image` | `src`, `width`, `height` | Raster export only decodes bounded base64 data URIs; anything else renders a placeholder. |

Every node also has `id` (GUID, unique in the document), `order` (sibling sort key, see below), optional `name`, `visible`, `locked`, `transform`, and `style`.

**Style**

```json
"style": {
  "fill":   { "color": "#336699" },
  "stroke": { "color": "#000000", "width": 2, "cap": "round", "join": "round" },
  "opacity": 1
}
```

- Colors are `#rgb`, `#rgba`, `#rrggbb`, `#rrggbbaa`, `rgb()`, or `rgba()`. Named colors (`black`, `currentColor`) are rejected (`STYLE002`/`STYLE003`).
- `fill.tokenRef` / `stroke.tokenRef` reference a color token instead of a literal (`--fill-token` / `--stroke-token` on the CLI, `fillToken` / `strokeToken` over MCP).
- `fill.gradient` (linear or radial) takes precedence over `fill.color`.
- `fillRule` (`nonzero` by default, or `evenodd`) decides which overlapping regions of a `path` or `polygon` are inside the fill; other node types ignore it. Set it with `agd add|update --fill-rule evenodd` (`fillRule` over MCP; `update --fill-rule __clear__` resets it).
- A node with no `fill` and no `stroke` renders nothing.

**Ordering.** Siblings render in ascending `order` (ordinal string compare), not array order. `order` uses the base-62 alphabet `0-9A-Za-z`, so `a0 < a1 < a2 < b0`. `agd add` and `agd reorder` maintain it for you; when you hand-write nodes, give every sibling a distinct value.

## Conventions that make documents reviewable

These conventions make diffs readable and reviews fast.

**One document per asset.** `icon-power.agd.json` contains exactly the power icon. Sprites and sheets are built at export time (`agd sprite`), not authored as one giant scene.

**Readable GUID families.** Hand-authored documents do not need random GUIDs. Choose a family per asset and number the nodes:

```
document 11111111-0001-0002-0001-000000000001
root     11111111-0001-0002-0001-000000000002
nodes    11111111-0001-0002-0001-000000000010, ...-000000000011, ...
```

Any well-formed GUID is accepted; the only rules are uniqueness within the document (`NODE002`) and document id != root id (`DOC006`). A reviewer can then tell at a glance which asset a node belongs to. `agd create --seed <N>` is the CLI's own deterministic alternative when you do not care about readability.

**Distinct, short `order` strings.** Number siblings `a0`, `a1`, `a2`, ... in the array order you wrote them. A container whose children share an `order` (including the case where you omitted it, since the default is `a0`) fails validation with `NODE010` and blocks every mutation with `INVALID_PROPERTY: ... duplicate sibling order`.

**Name every node** (`"name": "bolt"`, `"name": "outer-ring"`). Names show up in `agd inspect --tree`, `agd list --tree`, and `list_nodes`, and a reviewer reads names, not GUIDs.

**Keep the root honest.** Root `width`/`height` equal the canvas; `clipContent: true`; no transform on the root.

**Explicit over implicit** in committed files: write `"visible": true`, `"locked": false`, `"opacity": 1` if the consumer's export pipeline compares serialized output, because `agd` writes them on save.

**Commit source and output together** when a downstream project consumes the SVG; the `.agd.json` is the source of truth and the SVG is a build artifact you can regenerate with `agd export`.

## The icon recipe

Small, single-color UI icons are the best-tested use of AGD. The recipe:

1. **Canvas 24 or 32 px, no background.** `agd create <name> --template web-icon-32` (or `web-icon-24`). Omit `canvas.background`; the web-icon profile rejects an opaque one (`WEBICON001`).
2. **Black fills, `currentColor` at export.** Use literal `#000000` for fills and strokes, then export with `agd export icon.agd.json --current-color "#000000" -o icon.svg` (or `agd sprite ... --current-color "#000000"`; MCP `export_document` takes `currentColor`). Every fill or stroke that resolves to exactly that color is written as `currentColor`, so the icon inherits the CSS `color` of its host element; gradient stops and the canvas background are left alone, and the option is svg-only. Internal color differences do not survive a monochrome icon, so shape carries the meaning.
3. **Geometry only.** No `text` (`WEBICON002`), no `image` (`WEBICON003`), no unknown node types (`WEBICON004`). Paths, rectangles, ellipses, lines, polygons, groups, and frames are allowed.
4. **Validate and export with the profile.**
   ```sh
   agd validate icon.agd.json --profile web-icon --strict
   agd export icon.agd.json --profile web-icon --strict --current-color "#000000" -o icon.svg
   ```
5. **Symbols and sprites.** `agd export icon.agd.json --symbol ic-power -o ic-power.symbol.svg` emits a bare `<symbol id="ic-power" viewBox="0 0 32 32">` fragment (svg only; `--scale`, `--width`, and `--height` are rejected in symbol mode). `agd sprite a.agd.json b.agd.json -o sprite.svg --strict --profile web-icon --current-color "#000000"` wraps one symbol per document in a single `<svg><defs>` sheet, using each document's `name` as the symbol id; names must therefore be unique and valid ids. Reference them with `<use href="#ic-power">`.
6. **Cutouts.** Draw the hole as a second contour and set `style.fillRule` to `evenodd` (`agd add ... --fill-rule evenodd`, or `agd update <doc> <node-id> --fill-rule evenodd`); SVG export writes `fill-rule="evenodd"` and raster rendering matches, so you never have to reason about winding direction. The default `nonzero` fills an inner contour wound the same way as its outer one. `agd path bool difference <outer> <hole>` also works (its output keeps holes in the opposite winding), and the geometry operations accept `--fill-rule evenodd` when their inputs already rely on it.
7. **Check legibility at target size.** Render at 1x (`agd export -t png`) and 4x, and look at both. Stroke width 2 on a 32 px canvas is a good default; below 1.5 px the mask disappears at 16 px.

Over MCP, the same recipe uses `create_document` with `template: "web-icon-32"`, `add_node` with `type: "path"` and `pathData`, `validate_document` / `export_document` with `profile: "web-icon"` and `strict: true`, `export_document` with `currentColor: "#000000"` for the monochrome SVG, and `export_document` with `symbolId` for the fragment.

## Tokens and palettes

Tokens let several nodes share a color and let a downstream design system supply values.

```sh
agd tokens set-color doc.agd.json primary "#0066cc"
agd tokens set-color doc.agd.json accent "{primary}"          # alias
agd add doc.agd.json rectangle -w 100 -h 40 --fill-token primary
agd tokens list-colors doc.agd.json
agd tokens remove-color doc.agd.json accent
```

Token values are strict colors or aliases (`primary` or `{primary}`); missing or cyclic references are validation errors (`TOKEN003`, `TOKEN006`). Exporters resolve `tokenRef` to the literal value when writing SVG or raster output.

Bundled palettes populate the color map in one step: `agd tokens list-palettes` shows them (`tailwind`, `material`, `colorbrewer-qualitative`); `agd tokens apply-palette doc.agd.json tailwind` adds the palette's entries to the document.

DTCG (Design Tokens Community Group) files round-trip: `agd tokens export doc.agd.json -o doc.tokens.json` (add `--resolve-refs` to flatten aliases) and `agd tokens import doc.agd.json tokens.json`. `$description` and other DTCG metadata are not preserved.

MCP equivalents: `set_color_token`, `remove_color_token`, `list_color_tokens`, `apply_palette`, `list_palettes`, `import_dtcg_tokens`, `export_dtcg_tokens`.

Icons that will inherit their color from CSS should keep literal `#000000` (exported with `--current-color "#000000"`) rather than token references; tokens are for multi-color art and layouts.

## Path authoring tips

- **Use absolute commands** (`M`, `L`, `H`, `V`, `C`, `S`, `Q`, `T`, `A`, `Z`). Relative commands are accepted, but absolute coordinates are easier to review against the canvas and to edit by hand.
- **Prefer integer-friendly coordinates** on the pixel grid (`M18 2 L8 16`). On a 32 px canvas, half-pixel coordinates blur edges at 1x. Reserve decimals for curves.
- **Close shapes with `Z`.** An unclosed path with a fill still fills, but strokes and boolean operations behave better with explicit closure.
- **Elliptical arcs work in geometry operations.** `agd path bool`, `agd path offset`, `agd path union`, their MCP twins, and bounds accept `A`/`a`, including compact SVG flags. Geometry converts arcs to cubics and flattens them; SVG export preserves the original path data. The first release, 0.1.0, rejected arcs in geometry operations; 0.2.0-preview.2 and later accept them.
- **Build shapes with booleans instead of hand-solving intersections.**
  ```sh
  agd path bool union "M0 0 L20 0 L20 20 L0 20 Z" "M10 10 L30 10 L30 30 L10 30 Z"
  agd path bool difference "M0 0 L32 0 L32 32 L0 32 Z" "M8 8 L24 8 L24 24 L8 24 Z"
  agd path union "M0 0 L8 0 L8 8 L0 8 Z" "M8 0 L16 0 L16 8 L8 8 Z"
  agd path offset "M4 4 L28 4 L28 28 L4 28 Z" 2 --join round
  agd path union "M0 0 L32 0 L32 32 L0 32 Z" "M8 8 L24 8 L24 24 L8 24 Z" --fill-rule evenodd
  ```
  `--fill-rule nonzero|evenodd` (`fillRule` over MCP, default `nonzero`) tells the operation how to read overlapping contours in its inputs; use `evenodd` when the input path is drawn for `evenodd` rendering so the hole survives. Each prints a new `d` string (`-f json` for the envelope) that you paste into `--path-data` or the node's `d`. Curves are flattened deterministically; output contours are polygons.
- **Offsets make outlines.** A positive `path offset` grows the shape, a negative one shrinks it; subtracting the shrunken shape from the original (`path bool difference`) yields a ring-shaped outline that renders as a fill, which masks better than a stroke.
- **Keep the whole shape inside the canvas.** Geometry outside the root frame is clipped when `clipContent` is `true`, which is the default.

## Compare vector marks

Use a sheet to check whether a mark still reads at icon size. The matrix renders
each tile at its requested size, then repeats the pixels so narrow gaps stay visible.
Look for `contactSheet` in `get_capabilities`. This experimental tool now requires
`refs`; remove the old `paths` argument.

```sh
agd contact-sheet mark.agd.json --sizes 16,32 --backgrounds '#fff,#111,checker' \
  --zoom 4 --labels --no-system-fonts -o review.png -f json
```

Equivalent MCP `render_contact_sheet` arguments:

```json
{"refs":[{"document":"mark.agd.json"}],"sizes":[16,32],
 "backgrounds":["#fff","#111","checker"],"zoom":4,"labels":true,"systemFonts":false}
```

Each row is one reference. Columns follow size order, then background order.
`--transpose` swaps the axes. Use `path#<node-guid>` (the last `#` followed by
a canonical GUID) or `{"document":"mark.agd.json","nodeId":"…","label":"Detail"}`
to isolate a subtree. Its crop excludes ancestors and uses geometry bounds, so
stroke overflow may clip. Set `--label` once per input in order to override names;
`--labels` draws the captions. Matrix labels always use bundled Inter. Tile and
grid fonts respect the usual font options.

To specify individual columns, replace the shorthand flags with repeated
`--condition '{"size":16,"background":"checker","zoom":3,"label":"Small"}'`
or pass the objects in MCP `conditions`. Size is `native`, `fit` (uses `--cell`,
default 128), or a 1–4096 px long edge. Shorthand defaults to fit, source ground
and zoom 1. Zoom is 1–16. Use `null` for the source background (none on a crop),
`checker` or an opaque CSS colour. `--background` sets the sheet itself and must
be opaque in a matrix. Without conditions or shorthand, the usual grid fits
documents into square cells; `--columns` applies only to grids.

The matrix map includes exact source SHA-256 values, relative paths (null outside
the working directory), normalized conditions, diagnostics and cell and image boxes.
Use the CLI for sheets larger than MCP's 2048 px per side. Limits: 64 matrix inputs,
32 conditions, 256 cells or grid inputs, 8192 px per side, 64 million pixels,
256 Unicode scalars per explicit caption and 4 MiB of UTF-8 map data
(including CLI JSON indentation, excluding transport envelopes). In text mode, the CLI prints
up to 64 diagnostics from the map, then a truncation notice if needed. Use
`-f json` to read all reported notes. If the formatted map exceeds 4 MiB,
split the inputs or conditions into smaller sheets. CLI sheets work
from read-only projects when the output directory is writable. Save the PNG
outside the input font directories.

Use trusted, quiescent local files. The tools check document string limits
before measuring text. Vector documents are limited to 16 MiB each;
distinct documents plus counted font files to 64 MiB. Up to 16 font directories,
256 entries per inspected directory. Fonts over 8 MiB are skipped. Where asset
inspection is admitted, links and special files are refused before opening. Other
profiles retain the older read path: a linked font is skipped, but a special file
can still block a read. Use Linux x64 for qualified results.

## Raster export sizing

`scale` uniformly scales geometry and the logical viewport. `width`/`height` override
that viewport **before scaling**; they crop or pad rather than fitting artwork.
For example, a 128×128 canvas at 32×32 pixels uses:

```sh
agd export mark.agd.json -t png --scale 0.25 -o mark-32.png
```

MCP: `export_document(idOrPath="mark.agd.json", outputPath="mark-32.png",
format="png", scale=0.25)`. A 128×64 canvas at the same scale produces 32×16,
preserving aspect ratio. Adding `width=64` crops the logical viewport to its left
64 units, producing 16×16 at that scale; it does not squeeze the whole artwork.
Frame clipping still applies. For `--node` / `nodeId`, scale applies to the subtree's
own bounds; width/height overrides are rejected. See
[asset-manifest sizing](asset-pipeline.md#export-options).

## MCP session tips

- **Working-directory confinement.** Start the server with `agd-mcp --working-directory /path/to/designs`. Every `idOrPath`, `outputPath`, `svgPath`, `descriptorPath`, and token path is resolved inside that directory; anything that escapes (`../`, absolute paths elsewhere) fails with `PATH_ESCAPE`. `list_documents` enumerates only that directory. `preflight_artifact` and `verify_artifact` reject lexical root escapes before path probes and complete confinement (which can inspect attributes) before Core inventory/content reads; payloads are confined beneath the descriptor's bundle directory.
- **Ids versus paths.** `create_document` accepts `outputPath`, for example
  `icons/ic-power.agd.json`, and returns its `locator`, `rootId` and `revn`.
  Address readable-path documents by that locator; mutations save back to the same
  file. Omit `outputPath` for GUID-store creation. Existing files require `force:true`.
- **Typed batches (0.3 wire cutover).** `apply_patch.operations` is an actual array
  of operation objects; align/distribute `nodeIds` is an array of GUID strings.
  Earlier string-encoded inputs are rejected. The CLI still reads patch JSON from
  a file/stdin/inline text and accepts its documented node-selection flags.
- **`expectedRevn`.** Document mutations (`add_node`, `update_node`, `delete_node`,
  `move_node`, `reorder_node`, `apply_patch`, `align_nodes`, `distribute_nodes`,
  `fit_frame`, `set_color_token`, `remove_color_token`, `apply_palette`,
  `import_dtcg_tokens`) accept it. Use the last observed revn; mismatch is
  REVISION_CONFLICT, omission chooses last-writer-wins. Creation uses exclusive/force
  semantics; native edits require the separate three-field snapshot token.
- **Git history.** Track project sources, manifests/settings and required artwork, not local lock markers or rebuildable caches. AGD does not operate Git. Pause writers before checkout/restore/merge, then reload and validate: `revn` can move backwards or repeat across branches, and Git does not take AGD's locks. Discard cached revisions and pre-restore plans. Git history is not semantic undo or request deduplication; inspect the document after a lost response rather than blindly repeating a mutation.
- **`render_preview`** defaults to an aspect-preserving <=512px thumbnail without
  upscaling. Explicit `scale` is 0.1..4; effective output remains <=2048px per side.
  Explicit width/height retain logical viewport semantics rather than fitting geometry.
- **Bounded inspection.** `list_nodes` accepts subtree `nodeId`, `offset`, `limit`
  (default 100, max 1000) and relative `maxDepth`; inspect `total`/`hasMore` before
  assuming a complete listing. `get_document_json(nodeId)` returns only that canonical
  subtree, while omission explicitly requests the whole document.
  Core scan budget is 100000 nodes/depth128 with cooperative cancellation; oversized
  trees return RESOURCE_LIMIT rather than unreachable pages. Stdio messages are
  bounded to 8 MiB; Core/CLI patch arrays remain 16 MiB, so transport can reject earlier.
  Returned summary depth is relative to the selected root; absolute document paths
  remain available. Unrelated later subtrees and pruned relative depths are not scanned.
- **`export_document`** writes files (`format`: `svg`, `png`, `jpeg`, `webp`) and accepts the same `profile`, `strict`, and `symbolId` options as the CLI. Raster width/height override the logical viewport; use `scale` to resize geometry. Out-of-range dimensions/scale are rejected, not clamped.
- **`get_document_json`** returns the canonical JSON when you want to reason about the whole tree; `list_nodes` is the cheaper summary.
- **Read the reference resources** (`agd://agent-guide`, `agd://format`, `agd://schema`) with `resources/read` when you need the document model; they are the same files as this repository's `docs/` and `schemas/`.
- Tool results carry `isError` at the protocol level and the `{ ok, data | error }` envelope in both `structuredContent` and the text block; parse the envelope and branch on `error.code`.

## Native layered still-pixel recipe

Native still assets are source directories (`asset.agd-pixels.json` plus immutable
`payloads/`), separate from vector `.agd.json` files and supplied-artifact descriptors.
The supported release profile is .NET 10 Linux x64. Create uses a nonexisting asset
directory beneath an existing parent; edits persist immediately.

CLI journey:

```sh
agd pixels create artwork/icon.pixels --name icon --width 64 --height 64 -f json
agd pixels inspect artwork/icon.pixels -f json
agd pixels edit artwork/icon.pixels --request edit.json -f json
agd pixels validate artwork/icon.pixels -f json
agd pixels preview artwork/icon.pixels --output artwork/icon-preview.png -f json
agd pixels export artwork/icon.pixels --output artwork/icon.png -f json
agd pixels check artwork/icon.pixels --output artwork/icon.png -f json
```

The MCP journey is create_pixel_asset → inspect_pixel_asset → edit_pixel_asset →
validate_pixel_asset → preview_pixel_asset → export_pixel_asset → check_pixel_export.
`create_pixel_asset` takes `assetDirectory`, `name`, `width`, `height` and returns
`data.state.snapshot` plus `data.initialLayerId`. Inspection returns `data.snapshot`
and `data.layers` ordered bottom to top; layer IDs are `layers[i].id`.

Replace the three placeholder strings below with the exact returned snapshot/layer
values, preserving integer revision spelling. Save this object as edit.json for CLI,
or pass it as the actual `request` object to edit_pixel_asset alongside `assetDirectory`.

```json
{
  "expectedSnapshot": {
    "assetId": "<ASSET_ID>",
    "revn": 1,
    "sourceDigest": "<SOURCE_DIGEST>"
  },
  "operations": [
    {
      "op": "fill", "layer": "<LAYER_ID>", "target": "pixels",
      "rect": { "x": 16, "y": 16, "width": 32, "height": 32 },
      "rgba": "#336699ff"
    },
    { "op": "addLayer", "name": "Highlight", "alias": "highlight" },
    {
      "op": "fill", "layer": "@highlight", "target": "pixels",
      "rect": { "x": 20, "y": 20, "width": 8, "height": 8 },
      "rgba": "#ffffff80"
    },
    { "op": "attachMask", "layer": "@highlight" },
    {
      "op": "fill", "layer": "@highlight", "target": "mask",
      "rect": { "x": 20, "y": 20, "width": 4, "height": 8 }, "value": 0
    },
    { "op": "setOpacity", "layer": "@highlight", "opacity": 0.75 }
  ]
}
```

An edit contains 1..64 operations within 1 MiB and increments revision once when
the final state changes. Layer aliases are local to that batch. Colors are exact
lowercase `#rrggbbaa`; rectangles are nonnegative integers entirely inside the canvas.
An attached mask starts fully covered; mask fill uses `target:"mask"` and a byte
`value` field. Use `inspect_pixel_region` with `layerId`, `target` and a `rect`
to read actual samples (at most 4096 entries), rather than guessing from a preview.

Keep the whole `{assetId,revn,sourceDigest}` token unchanged. A stale token returns
REVISION_CONFLICT; inspect and reconsider the edit instead of blindly replaying it.
Optional read guards for preview/export/check use `expectedReadSnapshot` with the
same three fields. Re-read after Git restore or any successful edit. Native objects
are closed: omit optional fields rather than sending null; duplicates, unknown
fields and unsupported numeric spelling are rejected before typed binding.

Validation can complete with `ok:true` and `data.valid:false`; inspect validity.
Check reports PIXEL_OUTPUT_DRIFT (CLI exit 6) when an existing export differs.
Existing export destinations require `overwrite:true` / CLI `--overwrite`.
MCP preview returns one inline PNG; exported bytes and sources remain on disk.
This create/edit workflow does not animate frames or build an asset manifest. To start
from a supplied PNG, use the development source's [preserved still import](native-still-import.md).

## Troubleshooting

The codes agents hit most, and what to do:

| Code | Meaning | Fix |
|------|---------|-----|
| `NODE010`, or `INVALID_PROPERTY` "... duplicate sibling order" on a mutation | Two siblings share an `order` (often because it was omitted and defaulted to `a0`). | Give each sibling a distinct base-62 `order` (`a0`, `a1`, ...). |
| `NODE002` | Duplicate node id. | Renumber within your GUID family. |
| `NODE003` / `NODE009` | `order` empty or outside `0-9A-Za-z`. | Use short base-62 strings. |
| `DOC006` | Document `id` equals root `id`. | Give the root its own GUID. |
| `STYLE002` / `STYLE003` | Fill/stroke color is not hex or `rgb()`/`rgba()`. | Replace named colors (`black`, `currentColor`) with `#000000`. |
| `STYLE012` | `fillRule` is not `nonzero` or `evenodd`. | Fix the value or clear it (`update --fill-rule __clear__`). |
| `CANVAS009` | Invalid `canvas.background`. | Use a hex color or omit the field. |
| `WEBICON001` | Web-icon profile requires a fully transparent background. | Omit `canvas.background` (or use `#00000000`). |
| `WEBICON002` / `WEBICON003` / `WEBICON004` | Text, image, or unknown node in a web icon. | Convert text to paths outside AGD, drop images, fix the `type`. |
| `PATH001` (warning) | Empty path `d`. | Fill in the geometry; `--strict` treats warnings as failures. |
| `TEXT002` (warning) | Font weight outside 100-900. | Use a standard weight (400, 700). |
| `TOKEN003` / `TOKEN006` | Cyclic or missing color token reference. | `agd tokens list-colors` and fix the alias or `tokenRef`. |
| `INVALID_DIMENSIONS` | Canvas or override size is not finite/positive (or over 100000). | Check `-w`/`-h`, template, and export overrides. |
| `INVALID_ARGUMENTS` "Unknown template" / "Unknown validation profile" / "--current-color only applies to svg export" | Bad `--template` or `--profile` id, or `--current-color` on a raster export. | Valid templates: `web-icon-32`, `web-icon-24`, `social-1200x630`; the only profile is `web-icon`; use `--current-color` with `-t svg` only. |
| `PATH_OP_FAILED` | Invalid or out-of-bounds geometry input. | Check path syntax, arc flags (0 or 1), finite coordinates, and resource limits. The first release, 0.1.0, also required arcs to be converted to cubics by hand. |
| `NODE_NOT_FOUND` / `PARENT_NOT_FOUND` / `PARENT_NOT_CONTAINER` | Bad node or parent id in add/update/move. | Copy ids from `agd list -f json` or `list_nodes`; parents must be `root`, a frame, or a group. |
| `REVISION_CONFLICT` | `expectedRevn` is stale. | Reload, read the current `revn`, and retry the mutation. |
| `PATH_ESCAPE` | A path left the MCP working directory. | Use relative paths inside the working directory. |
| `STORE_CONFLICT` | A store-backed command's store (`./.agd` for the CLI, the working directory for MCP) would sit inside another store, or would contain one (another `.agd-store.lock` below it). | Inside another store: run from outside the reported store root, or use file-only commands (`agd path ...`, `validate`, `assets`). Containing one: move or remove the reported inner store, or start from a directory that does not contain it. |
| `DOCUMENT_NOT_FOUND` | Unknown id or path. | `list_documents` / `agd list-documents` to see what exists. |
| `ARTIFACT_VERIFY_BUSY` | Another verification is active in this host. | Wait for it to finish before making another call; there is no server queue. |
| `ARTIFACT_PNG_INVALID` | Invalid PNG structure or, for verification, compressed stream/samples. | Correct the supplied PNG and matching descriptor claims; preflight alone cannot establish decodability. |
| `RESOURCE_LIMIT` during verification | An inherited input bound, DEFLATE block limit or cooperative time budget was exceeded. | Check the [bounds](provided-artifacts.md#verification-bounds-and-errors); do not treat this as admission or a hard-sandbox stop. |

Document validation codes not listed here are documented in [`format.md`](format.md#validation-error-codes); validation diagnostics carry a `path` (for example `root.children[2].style.fill`) that points at the offending field. Artifact preflight and verification use the [separate error reference](provided-artifacts.md#result-and-errors) with [verification additions](provided-artifacts.md#verification-bounds-and-errors); their bounded messages include a metadata location when available, but a separate `error.path` is not guaranteed.
