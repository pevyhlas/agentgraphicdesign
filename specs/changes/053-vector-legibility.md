# Change: Measure coverage, contrast and safe zones for small vector artwork in Core

**Opened**: 2027-01-02 · **Parts**: P1 · **Journeys**: J-01, J-02
**Tags**: artwork, review
**Tier**: T3
**Parent**: 012-review-analysis

## Intent

Measure which parts of an icon disappear against a chosen background before
building [platform assets](048-artwork-production.md#outcome-checkpoint).

## Spec edits

| Level | ID | Edit | Note |
|-------|----|------|------|
| L2 | P1.B-15, P1.B-16 | Add guarantees with implementation | Keep crop and font policy |
| L1 | D-26 | IN-7516d5d6518a r1: sampled contrast | S05a only; preserve D-27 limits |

## Bounds

- C-01, C-03, C-04: .NET Core owns measurements, Skia rasterizes. Reuse licensed fixtures.
- Q-01, Q-02: per-platform results disclose sensitivity to subpixel shifts.
- C-06, C-10, Q-03, Q-04: bound inspected reads, snapshots, work and results; no writes or host paths.
- C-08, C-09: synthetic vectors only. No format, manifest or tool cutover.
- C-11, Q-05: Linux x64 evidence. Keep D-26's off-profile read deviation and the D-28 gate.
- Others in scope: hold.

## Approach

Baseline `063cb08`. **New wording** for 012 PR-5 T011/T012 and the S05a part of
[012 A3](012-review-analysis.md#acceptance) (AC-10–15 as a group). Individual text
is unavailable. [IN-fd48d02323fc r1](013-brand-workflow-uptake.md#missing-acceptance-text-for-s04-and-s05)
requires design review. Preserve raster checks and semantic capture comparisons.

[D-26](../decisions/D-26.md#legibility-analysis-core-over-rgbaimage), 012/D8–11,
D18, D24–28: use the review reader, one inspected session and one lossless builder
snapshot. D-10 isolates the selected subtree. Its authored root defines auto regions;
exclude generated wrappers. Keep visibility, clipping and inheritance inside it.
Explicit IDs must exist in the subtree and be unique with no ancestor overlap.
Permit the selected root itself. Auto with no visible children reports unsupported
region checks. Never enable hidden nodes. Limit both selection modes to 32.

Use explicit sizes in request order, charging repeats. Fit the longer edge as for
matrix tiles. Validate the reference size but defer its raster to S05b. Apply D-26
defaults; compare contrast thresholds in [1,21]. Remove canvas background. Render
the artwork and each region alone, plus a mask of remaining paint when present.
Residual paint excludes samples from exclusive colour even behind an opaque region.
It has no region identity. Use stable ordinal paint order, independent of ID order.
Analysis requires complete pixel decoding. Missing, invalid or partial images:
`unsupported` with node ID and no measurements for the reference. No placeholder,
host label or fetch. Propagate cancellation and limits. Preserve exports and sheets.

Use D-26 ownership, coverage, core means, overlap and four-neighbour pairs.
Composite over each ground, rounding once to a byte. Report `placementSensitive: true`.
Report missing colour or ownership as unsupported, retaining measured zero coverage.
Use D-26's literal table, unrounded comparisons and rounding rule with six decimals.
Always report adjacent ratios; enforce on request. Test the square safe zone at
pixel centres on artwork only, boundary safe ([D-24](../decisions/D-24.md)).

Use D-26 identity, digest, path and outcome precedence. Include settings, IDs,
sizes, colour bases, steps, findings and measurements for completed steps only.
Retain 64 ordered diagnostics plus notice per call, deduplicated across tiles.
Leave CLI/MCP, gallery, topology, widths and their evidence in 012.

### Work accounting

[D-27](../decisions/D-27.md#resource-limits-q-03): preflight all raster pixels before
drawing. For P pixels, R regions, G grounds and S surfaces (1 + R + residual if
needed), charge P×S per size. Above 64,000,000 total refuse with `RESOURCE_LIMIT`.
Reserve analysis operations in size order with checked 64-bit counts. One S05a step
per size, no partial result. At insufficient balance mark the entire suffix incomplete.
Use test-only injection below the 2^32 inclusive ceiling. Check cancellation within
long scans. Release buffers between sizes.

Count two initial visits per snapshot node for indexing and ordering. Reserve per
size three node visits for each of S masks plus a restore, P×S sample reads, P×R ownership
and exclusivity visits, P coverage/colour visits, 2P neighbour checks, P if safe
zone requested, and G×(1 + 2R + R×(R−1)/2) colour and comparison units. These count
logical operations. Existing renderer, node and text limits still apply.

Share 64,000,000 text units across crop measurement, artwork and all masks and sizes.
Before shaping each wrap candidate or final line (even empty), charge UTF-16 length
plus 64. Exceeding this separate guard raises `RESOURCE_LIMIT` without partial output.

Independently cap analysis source decoding at 64,000,000 pixels per call.
Check embedded headers and codec agreement, then debit checked width×height before
pixel allocation and decode on every draw across sizes and masks, including repeats.
On excess return `RESOURCE_LIMIT` without partial results. Draw from that decode.
Keep one RGBA8 source buffer (≤256,000,000 bytes), dispose on every path before
the next draw and retain no decoded cache. Include codec and sampling overhead in RSS.

## Tasks

- [ ] T011 Measure small marks in one bounded Core operation; 012 PR-4; A1–A4
- [ ] T012 Prove measurements and resource limits with independent fixtures; T011; A1–A4

## Checks

- A1, D-26 ownership and coverage: hand-count alpha 0/1/127/128/255, overlap,
  identical paint behind a region, reversed selections, repeated sizes,
  group opacity, empty regions, tokens and isolated leaves. Verify areas and fractions.
  Compare missing, corrupt, truncated, hidden and valid embedded images. Prove
  no placeholder or host font access and unchanged ordinary exports.
- A2, D-26 contrast, 012 IN-2 and RC-05–07: verify the entire table independently,
  1:1, 21:1, threshold rounding, translucent plateau, 75% boundary, two-colour mean,
  corner-only contact and overlapping cores. Measure edge and centre samples and
  record the contrast margin of a synthetic anti-aliased badge and failing control.
  Reproduce [shifted bars](https://github.com/pevyhlas/agentgraphicdesign/pull/48#issuecomment-8315831203)
  independently: 170→255, 3:1 reversal and disclosure. Check ±1 for uniform
  controls with stable peak opacity.
  Anchor weight 400 with bundled Inter and the checked OFL Noto Sans fallback.
- A3, D-24/D-26: independently count at, inside and outside the circle at 127/128
  with opaque canvas, and reject non-square requests. Check identity, ordering,
  findings, failed before incomplete before unsupported before passed, and repeats.
- A4, 012 work-bound and [D-27](../decisions/D-27.md#verification-layers-every-slice-cites-this):
  at and one past each limit, zero draws on pixel refusal, exact step boundary,
  cancellation and disposal. Count reads, copies, loads and draws. Compare input
  entries and hashes after success, refusal and cancellation. Measure a tagged
  Linux x64 child at 64 Mpx, maximum regions, sizes and grounds across legal plans,
  including the 64 MiB combined boundary and worst legal font inputs. Require ≤60 s
  and ≤2 GiB peak. Preserve 012's reduction order on a miss. Gallery trial stays open.

Time whole children and peak RSS. Test 64,000,000 and 64,000,001 output pixels,
then 32 regions plus residual at eight 485 px squares, four grounds and safe zone.
Count font loads with actual text at 16×256 candidates and maximum valid font bytes.
Independently count growing wrap prefixes on a wide line of short words over eight
full and isolated renders near the text allowance. Include crop work at and one past.
Time compressed images: 16 draws of a 2000 px square and a single 8000 px square.
Independently count decodes and live buffers. Refuse the next 1×1 before allocation.

## Acceptance

| Item | Proves | Check | Attempts | Result |
|------|--------|-------|----------|--------|
| A1 | P1.B-15, Q-02 | Ownership and coverage controls | 0 | NOT_RUN |
| A2 | Q-01, P1.B-16 | Independent contrast, badge and font controls | 0 | NOT_RUN |
| A3 | Q-01, Q-02 | Safe zone, report and precedence controls | 0 | NOT_RUN |
| A4 | Q-03, Q-04 | Work-bound child, boundaries and unchanged inputs | 0 | NOT_RUN |

## State

**Step**: approach
**Waiting on**: independent design review
**Next**: Review decode limits (correction 2 of 3) before T011 on `053-vector-legibility`.
[#48](https://github.com/pevyhlas/agentgraphicdesign/pull/48#issuecomment-8316920981):
prior issues resolved. No holds. Authority through .20 per 048; all gates apply.
