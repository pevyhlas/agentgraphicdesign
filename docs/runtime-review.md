# Review captures and extracted icons

Use the [Core authoring API](production-authoring.md) in .NET 10. Supply
already-admitted PNG bytes, or construct `RgbaImage` from straight sRGB RGBA8.
The helpers have no file access. Rasterize the reference at the same viewport
size, scale and locale. Keep a second, known-damaged capture as a negative control.

```csharp
using PV.AgentGraphicDesign.Core.Authoring;
using PV.AgentGraphicDesign.Core.Pixels;

var reference = RuntimeReview.DecodeCapture(designPng);
var capture = RuntimeReview.DecodeCapture(runtimePng);
PixelRect[] regions = [new(0, 0, 320, 12), new(12, 12, 144, 48)];
var checks = RuntimeReview.Compare(reference, capture, regions, tolerance: 2);
var damaged = checks.Where(c => c.ChangedPixels > 0).ToArray();

var button = new ComponentMetrics(new(12, 12, 144, 48), 2, new(20, 20, 32, 32), 8);
var issues = RuntimeReview.CompareComponent(button, observedButton, tolerance: 1);
var font = RuntimeReview.CompareFont(
    new FontEvidence("Inter", 600, expectedFileSha256), observedFont);
```

Coordinates are top-left pixel coordinates. Include empty margins, panel fill,
portrait and text regions. Compare the whole capture if it fits the budget.
`ChangedPixels` counts each pixel once when any absolute channel difference
exceeds tolerance. `MaxChannelDelta` and both SHA-256 hashes of raw, top-down
region bytes include all differences, even hidden RGB. There is no scaling,
color management, OCR or automatic layout inference.

Use the runtime's measured bounds, border thickness, absolute icon rectangle
and gap. Disable `checkPosition` to compare repeated instances in different
locations. Results name differing metrics including icon inset. Supply the
actual resolved family, weight, font file SHA-256 and fallback flag from each
renderer. Family names are limited to 1024 UTF-16 code units. A reported fallback wins; missing file evidence cannot certify a
match. Font identity alone cannot guarantee identical shaping or rasterization.

## Extract a sheet

```csharp
var sheet = RuntimeReview.DecodeCapture(sheetPng);
var cells = RuntimeReview.ExtractIconGrid(sheet, count: 3, transparentBorder: 2);
var rejected = cells.Where(c => c.VisiblePixels == 0 || c.BorderViolations > 0);
```

Use the transparent square render from AgentBlender's `sheet` recipe.
1–64 cells run in row order, `ceil(sqrt(count))` per side, skipping unused
trailing cells. Dimensions must divide evenly. For other layouts pass explicit
rectangles to `Extract`. Each crop owns its RGBA buffer. Border violations count
pixels with alpha above `alphaThreshold` on any edge, counting corners once.
The default threshold is zero. Opaque labelled comparison sheets are unsuitable.

## Limits and host evidence

`design capture` on experimental.4 accepts non-interlaced RGB8 and RGBA8 PNGs.
RGB samples receive alpha 255 after unfiltering. Region hashes cover the resulting
straight RGBA bytes. A transparency key (`tRNS`) is unsupported. Motion sheets
and `RuntimeReview.DecodeCapture` retain the RGBA8 subset. Limits are up
to 40 MiB encoded, 8192 per side and 8,847,360 pixels, with a cooperative 15 s
deadline. Comparison and extraction accept 1–256 regions totalling at most
8,847,360 pixels, counting overlaps. Budget refusals use `RESOURCE_LIMIT`.
For raw sample review only, the decoder skips up to 1 MiB of CRC-checked
`eXIf`, `oFFs`, `pHYs` and `tEXt` before IDAT. Orientation, resolution and
offset metadata are ignored. Import and artifact checks retain their stricter
chunk policies and existing budgets.

For each target host retain the SDK, commit, OS, architecture, fonts, renderer,
viewport, region list, tolerances, hashes and counts. Use `RuntimeReviewTests`,
`RuntimeCapture_ReviewsUhdWithoutRelaxingImport` and
`RuntimeInventory_TracksSourceRevisionAndIndependentInstalledBytes` on the
same revision. These run with the Core and CLI suites. Keep advisory platform
results separate. A fixture pass does not extend the support matrix.
