# Deliver rendered artwork

Use experimental.4 or later. A `.delivery.json` file describes one set of
presentation exports. Start with a verified RGBA8 `mark.png`. Keep the original
and the producer's evidence. Check the SHA-256 against a trusted source before
recording it. A match establishes byte identity only.

```sh
agd design guide delivery > guide.json
jq --arg pin "$(sha256sum mark.png | cut -d' ' -f1)" \
  '.recipe | .inputs.mark.sha256 = $pin' guide.json > site.delivery.json
agd design check site.delivery.json
agd design export site.delivery.json -o ready
jq '.cases, .files' ready/index.json
```

In MCP, check `get_capabilities` for `formats.delivery:1` and `domains.delivery:true`.
Call `design` with `{"request":{"action":"guide","target":"delivery"}}`.
Save its `recipe` with the verified pin. Send `{"request":{"action":"check","source":"site.delivery.json"}}`
and then `{"request":{"action":"export","source":"site.delivery.json","output":"ready"}}`.
Both check and export render the same files and report the SHA-256 of the
generated index as `revision`. Check writes nothing. Export requires a fresh
directory under an existing parent. Use a new directory for the next run.

## What goes in the recipe

The top level has `version:1`, `inputs` and at least one of `outputs`, `board`
or `comparisons`. Use strict JSON and case-sensitive keys starting with a
letter or underscore, then letters, digits, underscores or hyphens (ASCII,
64 characters total). Comparison names may join simple keys with dots, up
to 256 characters total. Output names must also be distinct ignoring case.
Use relative paths below the recipe, without links. Every input, even unused,
has `file` and lowercase `sha256`. Use the original stored pixels; metadata
including orientation is ignored and stripped. For supplied screenshots set
`screenshot:true` to allow opaque RGB8 too. Screenshot inputs are review-only.
PNG constraints follow [runtime review](runtime-review.md).

You can pin a delivered RGBA8 PNG in another delivery recipe. Linked design
images use a stricter profile that rejects the encoder's `sBIT` chunk.
For a linked image, keep the original and make a separate RGBA8 copy without
ancillary chunks. Verify the dimensions and all decoded samples, then pin
the copy's own digest and record its provenance. A presentation export
does not establish producer verification.

For example, after defining `back` and `item` inputs, add this entry to `outputs`:

```json
{
  "badge": {
    "canvas": [256, 256],
    "layers": [
      {"input":"back"},
      {"input":"item","fit":"circle","padding":27}
    ],
    "widths":[128,256],
    "densities":[1,2]
  }
}
```

- Layers paint in order using premultiplied sRGB source-over. `trim:true`
  crops to the smallest box containing all nonzero alpha. Empty trim refuses.
  The canvas defaults to the first layer's size after trim. A layer's `rect`
  is `[x,y,width,height]` in canvas units, defaulting to the full canvas.
  `padding` insets it on all sides. Output edges round to nearest, ties to even.
- `contain` fits inside; `cover` fills and clips. `focus:[x,y]` distributes
  spare space or cropping from 0 to 1 (center by default). For square inputs
  and square placements, `circle` scales the farthest visible pixel center
  into the inscribed circle, rounding the scaled side down to even. This
  centers the original canvas and excludes trim and focus. Review thin edges.
- Each `widths` value times each `densities` value (default `[1]`, range
  1–4) produces one physical width. Equal physical widths share a file.
  Use the `srcset` width descriptors per output and CSS `imageSet` per base
  width. URLs are relative to the generated directory. The site owns the
  URL prefix, `sizes`, accessibility, HTML and CSS.
- `format` defaults to `png` (omit quality). `jpeg` and `webp` require
  `quality` 1–100. JPEG requires opaque pixels; set an opaque hex `background`
  such as `#ffffff`. Sampling uses Skia linear filtering with mipmapping
  requested. Scaling, premultiplication and lossy encoding can change colors,
  edges and hidden RGB. Review at target size before replacing existing art.
  Native linear Q24 layer evaluation remains separate.

## Compare states, themes and viewports

Give each captured state its own pin. Use the same dimensions, fonts and
browser settings within a pair. This fragment adds two rows and two columns:

```json
{
  "board":{"rows":["approved","current"],"columns":[
    {"key":"light","size":128,"background":"#ffffff"},
    {"key":"detail","size":32,"zoom":4,"background":"checker"}]},
  "comparisons":{"phone.dark.largeText":{"reference":"approved","actual":"current"}}
}
```

`board.png` shows aspect-fitted inputs with integer nearest zoom. `cases`
lists image and cell rectangles and full names if a caption is shortened.
Comparisons measure all original RGBA samples including hidden RGB.
Optional `tolerance` (0–255 per channel) and `allow` (changed pixels) default
to zero. Drift returns exit 1 or a completed MCP error, including measurements;
no directory is published. To inspect differences visually, export the board
alone or use `design capture` with a crop. Invalid input returns exit 2.
For pin drift, verify the upstream change before updating any hash.

## Inspect final PNGs offline (experimental.5)

Set `gallery` to a title (1–120 UTF-16 units, no controls) alongside `inputs`
and include a board or outputs. Open `ready/index.html` locally. Keep its
generated images beside it. The page uses no scripts or remote dependencies.
Open the image links for full resolution. The `index.json` cases include
the HTML hash and byte count. Regenerate in a fresh directory.

On any PNG group set `"analyze":["#ffffff","#181818"]` for measurements on
each distinct encoded width. Choose one to four distinct opaque grounds.
This option works without a gallery too. Inspect the machine results:

```sh
jq '.cases[] | select(.algorithm) | {file,reference,advisories,metrics}' ready/index.json
```

`agd.raster-legibility.v1` includes pixels with alpha ≥ 128. It reports:

- Coverage as foreground and total pixel counts. For each ground, minimum
  WCAG 2.2 contrast ratio after compositing the actual pixels in sRGB, and count
  below 3:1. The minimum rounds to six decimals after thresholding. This
  measures figure against ground; interior details, text and accessibility
  need separate checks. Empty and full masks lack silhouette contrast and
  span evidence. Try a transparent foreground export before flattening.
- Counts of horizontal and vertical single-pixel foreground spans and
  single-pixel gaps between foreground pixels. Corners and diagonals can
  contribute short spans. An isolated pixel counts once on each axis.
- 8-connected foreground islands and enclosed 4-connected background holes.
  Deltas subtract counts at the widest physical width in the same group.
  A decrease may mean loss or merging. Matching counts cannot prove that
  particular details survived. Single sizes have no comparison. Full masks
  and empty references also leave comparisons unavailable.

Advisories alone allow export. Screenshot drift still blocks publication.
Each analyzed PNG is limited to 4,194,304 pixels. Sum pixel counts multiplied
by (1 + ground count) across analyzed files: at most 16,777,216. The gallery
is limited to 512 KiB and counts toward the total byte limit.

## Limits

256 KiB recipe, 64 inputs (64 MiB total, 40 MiB each), 32 comparisons,
32 output groups with 1–16 layers and 1–16 widths each. Maximum 128 rendition
files plus one board and a 512 KiB index. Board: 32 rows, 16 columns,
128 cells, size 1–2048, zoom 1–16, product at most 4096. Each output is at
most 8192 per side and 8,388,608 pixels. Decode, comparison and output each
have a 33,554,432-pixel budget. The decode budget covers all inputs plus
each distinct PNG decoded for analysis. Source plus clip area across draws is limited
to 134,217,728 pixels. Output bytes: 32 MiB per file, 64 MiB total.
Split larger jobs. For incremental vectors use [projects](agent-guide.md#build-a-project);
for up to 512 document occurrences use the CLI [asset manifest](asset-pipeline.md).
