# Change: Compare vector artwork across raster sizes and grounds with a bounded contact sheet compositor

**Opened**: 2027-01-01

**Parts**: P1

**Journeys**: J-02

**Tags**: artwork, review

**Tier**: T3

**Parent**: 012-review-analysis

<!-- For a decision delivery carrier only: **Implements**: specs/changes/<change-id>.md#Tasks T003 -->

## Intent

Compare the same vector mark at delivery sizes on light, dark and checker grounds.
Preserve the pixels of a small export when magnifying it for review. This is 012
PR-3, the engine prerequisite for [048 A5](048-artwork-production.md#outcome-checkpoint).
The [owner's decision](013-brand-workflow-uptake.md#missing-acceptance-text-for-s04-and-s05)
requires fresh independent review of these new checks before implementation.

## Spec edits

| Level | ID | Edit | Note |
|-------|----|------|------|
| L2 | P1 rendering and export | Add in-process matrix guarantees with the implementation | No surface or document change |
| Programme | 011, 012, 013, 048 | Apply IN-fd48d02323fc r1, record consolidated publication | Preserve gates and remaining work |

## Bounds

- C-03, C-04: one .NET planning path, one Skia compositor. No new dependency.
- Q-01, Q-02: platform-independent cell maps, per-platform pixels, frozen legacy outputs.
- Q-03: bound grid and label work before drawing. One tile at a time; cancellation between tiles.
- Q-04, C-06, C-10: operate on prepared views without mutation, paths, writes or an extra file reader.
- C-08, C-11, Q-05: synthetic marks. Linux x64 evidence only; no new platform claim.
- C-09: internal addition. The public MCP cutover stays in 012 PR-4.
- Others in scope: hold.

## Approach

Baseline `81a5397`: P1 already supplies transient crops, inspected sessions and raw
RGBA8. Keep the existing semantic `design matrix` and presentation boards separate.
Use [D-26](../decisions/D-26.md#contact-sheet-matrix) and
[D-27](../decisions/D-27.md#resource-limits-q-03). The following restates 012 T006–T008
and the matrix portion of A1 as new checks. Individual historical AC wording is unknown.

Core plans the complete sheet from reference viewports and an ordered condition list.
The map retains both indices, safe labels, normalized conditions, row, column, cell,
image, raster size and zoom. Use reference-major order even when transposed. Native
means scale one, fit uses the requested cell size as the larger edge before zoom.
Use renderer rounding once. Centre the zoomed image in the largest width of its
column and height of its row, leaving odd spare pixels on the right or bottom.
Labels add the existing band below each cell and a minimum column width of 128.
Show the reference and condition together. Count Unicode scalars, sanitize controls,
bidi formatting and broken surrogates, and never split a pair when shortening.

Skia borrows one caller-owned render session and a source view for the current
reference. Use the prepared canvas or cropped node, preserving tokens. Null ground
keeps its background (none on a node). An explicit ground replaces the background
across the cell: render on transparent, then composite over the ground. Keep gaps
and label bands on the opaque sheet colour. Use only bundled Inter for matrix
labels. Share final composition and encoding with the legacy grid while keeping its
PNG decode, linear draw and original font policy intact.

PR-4 owns public references and paths, size shorthand, inspected reads, crop and
session orchestration, MCP inline limits, CLI/MCP parity, packaging and guidance.
Full 012 A1 stays open. No analysis, gallery, optical selection or producer changes.

## Tasks

- [ ] T006 Plan every reference and condition pair within bounds; 012 PR-2c; A1
- [ ] T007 Compose exact matrix pixels and preserve the legacy grid; T006; A2
- [ ] T008 Prove layout, samples, limits, safety and legacy parity; T006, T007; A1–A3

## Checks

Check repeated labels and references, non-square crops, transpose, partial alpha,
checker phase at each cell origin, exact nearest-neighbour blocks and both label
modes. Compare direct sizes against the wide legacy fixtures. A dimension mismatch
is `RENDER_FAILED`; a zero-rounded side or scale above 1000 is `INVALID_DIMENSIONS`;
a translucent sheet ground is `INVALID_PROPERTY`. Refuse an invalid last cell before
any raster call. Test all new limits at and above, including the arithmetic checks
for 257 cells and 64,000,001 pixels that legal axes cannot express. Include
cancellation, unchanged inputs, strict fonts, one font load and failed renders.

## Acceptance

| Item | Proves | Check | Attempts | Result |
|------|--------|-------|----------|--------|
| A1 | J-02, Q-03 | Exact maps for both orientations; size, count, label, zoom and sheet boundary refusals | 1 | PASS |
| A2 | Q-01, Q-02 | Independent decoded pixels, direct sizing and block replication on all grounds; mismatch refused | 1 | PASS |
| A3 | Q-01, Q-04 | Frozen Skia, CLI and MCP goldens, session reuse, failure and cancellation with unchanged inputs | 1 | PASS |

[Linux x64, bc635e3](https://github.com/pevyhlas/agentgraphicdesign/pull/46#issuecomment-8292003828):
152 placements, 5,849,232 magnified pixels, 3,950 source tests and 124 installed checks.
Full 012 A1 remains open for public controls.

## State

**Step**: review
**Waiting on**: closing revision checks and reviews
**Next**: Close for final review on `051-matrix-sheets`, [#46](https://github.com/pevyhlas/agentgraphicdesign/pull/46).
The first crop fixture lacked a document ID and stopped before rendering. With a
valid fixture all 94 focused tests passed. Release/operations review is inapplicable:
no workflow, packaging, version, deployment or platform support changes.
No holds or corrections. Standing authority as recorded in 048.
<!-- Verdicts live in publisher-authored PR reviews, never in this record (workflows/review.md). -->
