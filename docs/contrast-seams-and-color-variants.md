# Checking rendered text and textures and creating color variants

These experimental C# operations work in memory. The checks provide advisory
evidence for a particular rendering. They do not implement the D-26 legibility
analysis contract or certify accessibility.

Use `new TokenService().CreateGradientStop(document, "ink", 0.5, 0.8)` to
capture a color token at offset 0.5 with opacity 0.8. The result holds a
literal color. Regenerate the stops after changing the palette. Save each
variant as an ordinary document and compare with
`agd contact-sheet light.agd.json dark.agd.json --columns 2 --labels -o variants.png`.

```csharp
using FTPlus.AgentGraphicDesign.Core.Authoring;
using FTPlus.AgentGraphicDesign.Core.Lint;
using FTPlus.AgentGraphicDesign.Core.Rendering;
using FTPlus.AgentGraphicDesign.Core.Tokens;
using FTPlus.AgentGraphicDesign.Skia;

var result = RenderedTextContrast.Assess(document, textId, new SkiaRenderer(),
    ground: "#ffffff", requiredRatio: 4.5, scale: 1, minimumCoverage: 230);
var seams = NineSliceSeams.Validate(linkedPng, new NineSlice(4, 4, 4, 4),
    NineSliceMode.Tile, tolerance: 2);

var tokens = new TokenService();
var alternate = tokens.CreateColorVariant(document,
    new Dictionary<string, string> { ["accent"] = "#386fc4" });
var colors = tokens.GenerateColorVariants(alternate, "accent",
    [new("accent.light", Mix: .25), new("accent.dark", Mix: -.25),
     new("accent.faint", Opacity: .4)]);
```

## Text contrast

Supply a single text ID and an opaque CSS ground. The ground fills transparency
behind the authored canvas. Repeat the check for each relevant scale and ground.
The renderer uses one session, optional inspected fonts and no system fonts.
Review font substitutions in `Diagnostics`. Paths, gradients, images, clipping
and later paint participate in the full render. Resolve links before assessment.
Visible images must be embedded, noninterlaced RGBA8 PNGs in AGD's supported
PNG profile. The managed verifier checks framing, CRCs and the full compressed
pixel stream before rendering. Corrupt or unsupported images, including JPEG,
GIF and WebP, stop assessment. The embedded byte cap is 1,000,000 per image.

On a canonical private copy, render once with the text and once with just that
node hidden. Two additional black and white probes estimate visible coverage
independently of the original text color. Sampling uses the largest premultiplied
channel difference (default 230 of 255), excluding most antialiased edges.
Group opacity, blending and translucent overlays can reduce probe response.
Each sampled ratio uses the actual original and suppressed pixels flattened to
8-bit sRGB on the same ground, then WCAG relative luminance. `WorstX` and
`WorstY` identify the first minimum in row-major output pixel order.

| `Status` | Interpretation |
|---|---|
| `measured` | At least one sampled pixel changed. `Passed` requires every sampled ratio to meet the threshold. |
| `indistinguishable` | All sampled pixels were identical on the specified ground. |
| `occluded` | No probe response until removing later paint, confirmed with two additional probes. |
| `insufficientSamples` | No qualifying pixels, for example hidden, clipped or very thin glyphs. |

Only `measured` can pass. Empty samples have null ratios and coordinates.
Each call uses at most six renders of up to 8,388,608 pixels each, with an
8,192-pixel side limit checked before rounding. A separate 33,554,432-pixel
source budget charges each visible image occurrence at its original dimensions
for one verification and all six possible passes, even if scaled down or reused.
Probe coverage is an estimate; inspect the artwork when effects or partial
occlusion matter. Both contrast and color snapshots check the authoring tree
for cycles and size limits before serialization.

## Nine-slice source seams

The check compares adjacent columns or rows across every nonzero inset,
including the border strips. Tile mode also compares opposite ends of each
repeated band. For a raw `RgbaImage`, pass the four insets in left, top, right,
bottom order and select `repeatX` and `repeatY` independently. Insets must leave
a positive source center. A check with no seams cannot pass.

Each pair's delta is the largest absolute difference across alpha and
premultiplied RGB, rounded to the nearest byte. Only values above `Tolerance`
count as mismatches. `WorstOffset` is the first row or column with the maximum
delta. Deliberate sharp borders may trigger a mismatch. This checks source
continuity; inspect expanded output separately for partial repeats or resampling.

## Color variants

`CreateColorVariant` returns an independent canonical document with the same IDs.
It replaces existing color tokens with literals and preserves references to them.
`GenerateColorVariants` edits the supplied document in one batch, resolving
aliases once for the base color. Mix is a signed interpolation in encoded sRGB
from −1 (black) through 0 (unchanged) to 1 (white). Opacity multiplies source
alpha by a factor from 0 to 1. Results are literal hex colors in ordinal name
order. Existing differing values require `overwrite: true`; changing the source
through its aliases is refused. Each operation takes 1–256 entries, increments
the affected revision once on change and leaves it unchanged on identical input.
