# P1 Core engine — rendering and export

**Serves**: J-01, J-02, J-03; R-02, Q-01, Q-02 · **Code**: `src/PV.AgentGraphicDesign.Core/Export/`, `src/PV.AgentGraphicDesign.Skia/` · Part: [P1 Core engine](../p1-core-engine.md)

## What it does

- Exports vector documents to SVG through `IExportAdapter`, and to PNG, JPEG and WebP
  through `IRenderer` (Skia); a raster format is not an export adapter. The SVG root carries
  no `version` attribute, and image references use the SVG 2 `href` form, not `xlink:href`.
- Renders raster text with HarfBuzz shaping, resolving each family from explicit font
  directories, then the bundled Inter faces, then host-installed fonts. Host fonts are on by
  default for render, export and contact sheets and off by default in the asset pipeline;
  `--no-system-fonts` or manifest `systemFonts: false` makes text independent of the host.
- Composes SVG symbol sprite sheets, exports one node's subtree (D-10) and draws contact sheets.
- Emits image nodes as `<image href>` references; raster output decodes only bounded embedded
  data and draws a placeholder for paths and URLs, never fetching them.

Format reference: [docs/format.md](../../../docs/format.md).

## Behaviors

The optional [authoring helpers](../../../docs/production-authoring.md) expand
components, digest-pinned images and nine-slice panels into format 1 nodes.
The [palette and diagnostic helpers](../../../docs/contrast-seams-and-color-variants.md)
materialize colors and report advisory pixel evidence in process. There is no
live link resolution at render time. These helpers are C# APIs only. Test:
`ProductionAuthoringTests`, `ColorVariantTests`, `RenderedTextContrastTests`
and `NineSliceSeamTests`.

[Runtime review](../../../docs/runtime-review.md) compares bounded, equal-resolution
RGBA8 regions and explicit component and font evidence in process. At most 256
rectangles and 4096×2160 aggregate pixels per call. Capture review skips up to 1 MiB of
CRC-checked renderer metadata before IDAT per the guide. Import limits remain independent.
Tests: `RuntimeReviewTests`, `PngRgbaVerifierTests`.

- **P1.B-15 Isolated sub-node export**: exporting one node draws its subtree alone, cropped to
  its own bounds, without ancestor transforms or clipping, and resolves token references in
  paint and typography exactly as the whole document does; a node with no visible bounds fails
   with `NODE_NO_BOUNDS`. Test: `SubNodeExportTests`, `SubNodeRenderTests`, `ExportCommandSubNodeTests`.
- The shared internal transient builder takes one synchronized private snapshot; masks retain
  selected subtrees and ancestor chains without enabling authored-hidden nodes. Clearing a mask
  restores visibility; source/none backgrounds change only the snapshot, without another copy.
  Node crops use a fresh non-clipping probe and translated wrapper; ancestors are excluded.
  The legacy D-10 “ink” box is geometry-only: centered stroke overflow stays clipped at the
  raster viewport. SVG bytes and Linux x64 PNG hashes pin that behavior before the refactor.
  Tests: `TransientDocumentBuilderTests`, `SubNodeCharacterizationTests`.
- Raster sub-node bounds honor the caller's font directories and system-font policy. Measurement
  is non-strict because legacy crop geometry can include hidden text; the actual renderer retains
  strict-font enforcement for rendered text. A separate diagnostic walk skips hidden ancestor
  chains, preserves document order and deduplicates messages, capped at 64 plus a truncation note.
  Bounds notes use `BOUNDS_DIAGNOSTIC` on render and vector export results. SVG measurement uses
  the default font policy. Visible text is checked against existing export limits before measuring;
  transient measurement caps aggregate measured characters (including repeated wrapping probes)
  at 64,000,000 and refuses excess with `RESOURCE_LIMIT`. Hidden chains bypass the visible-text
  check. Tests: `SubNodeFontPolicyTests`, `TransientDocumentBuilderTests`.
- **P1.B-16 Deterministic fonts**: raster text resolves font directories, then bundled Inter,
  then host fonts when allowed; an unresolved family is substituted with bundled Inter and
  reported as `FONT_SUBSTITUTED`, and strict font mode fails instead. Byte-stable raster text
  (Q-01) assumes host fonts are off or the same fonts are installed on every host.
  Test: `FontPolicyUnificationTests`, `TextShapingServiceTests`.
- **P1.B-17 Reviewed golden output**: the reviewed golden SVG reproduces byte for byte from the
  sources and from installed packages. Test: `SvgExportRegressionTests`; package smoke.

## Interface guarantees

- `RenderFormat.Rgba8` is an in-process buffer, never an export format: straight sRGB RGBA,
  8 bits per channel, top-down row-major without padding, `width*height*4` bytes and MIME marker
  `application/vnd.agd.rgba8`. Core `RgbaImage` checks 1–8192 pixels per side, at most
  64,000,000 pixels and exact byte length; it wraps caller-owned memory without copying.
  Skia readback defines unpremultiplication; exhaustive alpha/channel characterization pins it
  against the managed PNG decoder. Encoders reject the raw member and undefined enum values.
  Tests: `Rgba8RenderTests`, `Rgba8UnpremultiplyCharacterizationTests`, `RenderFormatContractTests`.
- Legacy contact sheets retain their pre-refactor grid, cell-map and surface-output baselines;
  PNG hashes are Linux x64-specific, while cell maps and refusal messages are platform-neutral.
  Tests: `LegacyContactSheetCharacterizationTests` on Skia, CLI and MCP.
- [D-26 matrix sheets](../../decisions/D-26.md#contact-sheet-matrix) plan all cells before
  drawing. The in-process map preserves reference and condition order in either orientation.
  Each prepared view renders directly to straight RGBA8 at its requested size in one borrowed
  session. Integer zoom replicates samples over the selected ground. Labels use bundled Inter.
  Tests: `MatrixSheetTests`, `MatrixContactSheetTests`, `RenderSessionTests`.

- The D-26 review-input foundation resolves document-only `AssetReference` values against an
  explicit base. Only a last `#` followed by an exact canonical GUID selects a node. Native pixel
  names, inspected directories and captured schema content refuse in that order. The internal
  reader captures each distinct document once (16 MiB maximum); parsing, duplicate-key validation
  and SHA-256 use those original bytes. Output paths are relative POSIX beneath the base or null.
- Review inspection uses the shared `assetPipeline` gate. Where admitted, documents, font
  directories and every immediate entry are checked before opening; links and special files
  refuse. The non-admitted read path remains D-26's tracked deviation. A single immutable font
  set records ordinal `Load`/`Skip` candidates: at most16 directories,256 entries per inspected
  directory,8 MiB per counted font. Oversize fonts are skipped and uncounted; non-admitted
  candidate links skip before length inspection. Distinct document bytes plus counted fonts are
  bounded together at64 MiB, checked before reads and against actual captured bytes.
- Review colours parse with Core's CSS rules, decide opacity on the ties-to-even alpha byte and
  normalize to lowercase `#rrggbb`; authored document colours retain their semantics.
  Tests: `ReviewInputTests`, `InspectedFontSetTests`.
- `IRenderer.OpenSession` consumes an immutable inspected font set once. Skia opens only its Load
  entries in order, rechecks final reparse state, retains ordered capped skip diagnostics and never
  re-enumerates. Each sequential render borrows the session-owned catalog with its own shaping
  cache, SystemFonts/StrictFonts policy and diagnostics; nonempty FontDirectories are a programming
  error. The caller disposes the session on every path; partial load failure/cancellation disposes
  acquired faces. The default renderer session only accepts zero entries. Ordinary renders use
  the shared directory rules without the review inspection pre-pass, preserving export policy.
  Tests: `RenderSessionTests`, existing text-shaping and legacy sheet goldens.
- The [sheet operation](../../../docs/agent-guide.md#compare-vector-marks) shares one inspected
  session for crops, renders and grid labels. Measure isolated nodes on borrowed geometry,
  plan before rasterization and group identical crops for one private snapshot per group.
  Preserve the captured numeric precision and occurrence order in the result.
  Check shorthand products before expansion.
  Tests: `ReviewSheetTests`, `ReviewInputTests`, `LegacyContactSheetCharacterizationTests`.

### Small vector artwork

`VectorLegibility` applies [D-26](../../decisions/D-26.md#legibility-analysis-core-over-rgbaimage)
in process. One capture, private snapshot and inspected session serve the crop and all
sizes. System fonts default off. Automatic regions use the authored root's visible
children. Explicit regions are unique disjoint subtrees in paint order. Render artwork,
each region and any remaining paint separately on transparent ground. Residual paint
prevents exclusive sampling even behind opaque artwork. Never measure placeholders:
an unavailable or incompletely decoded image yields `unsupported` with its node ID and
no measurements. Diagnostic messages are distinct, ordered and capped at 64 plus notice.

The S05a checks are coverage, contrast and optional safe zone. A shift can change the
result. Compare unrounded ratios, report six decimal places and round channel means
only after compositing. Missing colour evidence leaves measured coverage available.
Reserve each size in order before drawing. An unaffordable step and the remaining
suffix have no measurements. Findings take precedence over incomplete or unsupported.

Preflight 64 million output pixels across all surfaces. Independently charge each
source decode before pixel allocation against 64 million source pixels, including
repeats. Release the single RGBA8 source after each draw. Across crop and all renders,
charge each text shaping request its UTF-16 length plus 64, up to 64 million units.
Exceeding these hard limits yields `RESOURCE_LIMIT` without partial results.

For the 2³² operation budget charge two visits per snapshot node initially. Per size:
three node visits per mask including artwork and restoration, one sample per surface
pixel, one ownership visit per region and pixel, three visits per pixel for coverage
and neighbours, one more for safe zone when enabled. Per ground charge one plus two
per region and one per possible pair. Tests: `LegibilitySamplesTests`,
`VectorLegibilityTests`, `scripts/legibility-evidence.sh`.

### Export fidelity

- Raster document colors use Core's CSS RGBA parser, including `#rgba` and `#rrggbbaa`;
  Skia's ARGB hex interpretation never overrides document semantics. Regression:
  `SkiaRendererTests.CssAlphaHexMatchesRgbaAcrossPaintAndBackground`.

- SVG export preserves supported semantics and documents lossy conversions (Q-02); token
  references resolve during export. Scene JSON is not embedded in SVG, so a round trip needs
  the original document.

## Failure semantics

- A missing font, an unsupported feature or a size past its limit is a structured diagnostic
  or error, never a silent substitute.

## Left open

- Node-scoped symbol fragments, ancestor-context export and multi-node selection (D-10).
