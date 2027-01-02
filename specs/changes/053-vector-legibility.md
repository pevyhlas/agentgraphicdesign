# Change: Measure coverage, contrast and safe zones for small vector artwork in Core

**Opened**: 2027-01-02

**Parts**: P1

**Journeys**: J-01, J-02

**Tags**: artwork, review

**Tier**: T3

**Parent**: 012-review-analysis

## Intent

An agent preparing an icon needs to know which part disappears against a chosen
background. [#47](https://github.com/pevyhlas/agentgraphicdesign/pull/47) makes the
pixels visible. Measure them by region before exposing a command or building the
[platform assets](048-artwork-production.md#outcome-checkpoint).

## Spec edits

| Level | ID | Edit | Note |
|-------|----|------|------|
| L2 | P1.B-15, P1.B-16, Q-01–03 | Add in-process guarantees with implementation | Keep isolated crops and session font policy |
| L1 | D-26, D-27 | none | S05a only; preserve S05b and gallery budgets |

## Bounds

- C-01, C-03, C-04: .NET Core owns measurements, Skia rasterizes. Reuse licensed fixtures.
- Q-01, Q-02: conflict on D-26 colour stability; [owner decision](../inbox.md#contrast-after-a-subpixel-shift).
- C-06, C-10, Q-03, Q-04: bound inspected reads, snapshots, work and results; no writes or host paths.
- C-08, C-09: synthetic vectors only. No format, manifest or tool cutover.
- C-11, Q-05: Linux x64 evidence. Keep D-26's off-profile read deviation and the D-28 gate.
- Others in scope: hold.

## Approach

Baseline `063cb08`. **New wording** for 012 PR-5 T011/T012 and the S05a part of
[012 A3](012-review-analysis.md#acceptance) (AC-10–15 as a group). Individual text
is unavailable. [IN-fd48d02323fc r1](013-brand-workflow-uptake.md#missing-acceptance-text-for-s04-and-s05)
requires fresh design review. The delivered-raster helper has no region identities.
Keep that path and semantic capture comparisons unchanged.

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
For analysis only, require successful bounded decoding of every rendered image,
including pixel data. On missing, invalid or partial data, stop before drawing a
placeholder or using a host typeface. Report `unsupported` with the affected node
and no measurements for the reference. Never fetch images. Propagate cancellation
and limit errors. Preserve ordinary exports and sheets.

Coverage sums the owner's region-alone alpha. Use four-neighbour owner pairs.
Core samples are owned and at least 75% of peak region-alone alpha. Average straight
RGB equally over exclusive core samples. Composite at the region peak over each
ground, rounding once to a byte. Otherwise use actual artwork RGB over owned core
samples and peak artwork alpha there; report overlap and skip ground enforcement.
Report missing colour or ownership as unsupported, retaining measured zero coverage.
Use literal linear-light values for all 256 bytes. Compare unrounded ratios; report
six decimals, ties away from zero. Always report adjacent ratios; only check them
when requested. Check the square safe zone at pixel centres, including the boundary
as safe, on complete artwork only ([D-24](../decisions/D-24.md)).

Keep algorithm and sorted checks, input digest, relative path or null, effective
settings, sizes, region IDs, measured values, bases, step status, ordered diagnostics
and findings. Use D-26 outcome precedence. Bound diagnostic retention to 64 plus
notice per call; never duplicate messages across tiles. Only completed steps have
measurements. Leave CLI/MCP, gallery, topology, widths and their evidence in 012.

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

Additionally share one analysis text allowance of 64,000,000 units across crop
measurement, whole artwork and every mask and size. Before each shaping request
charge its UTF-16 length plus 64 for the call, including wrap candidates, empty
and final lines. Exhaustion raises `RESOURCE_LIMIT` without partial output.
Keep this renderer guard distinct from the analysis step budget.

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
  Repeat the [shifted bars](https://github.com/pevyhlas/agentgraphicdesign/pull/48#issuecomment-8315831203)
  and single-colour controls independently under the owner-selected contract.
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

Use square edges 1024/1023/1022/1021/1020/989/957/940 with seven regions for
64,000,000 pixels and 1024/1020/1002/969/944 with twelve for 64,000,001.
Also measure 32 regions plus residual at eight 485 px squares, four grounds
and safe zone. Include separate font stress cases for 16×256 candidate files
and maximum counted bytes with valid faces. Include actual text and report
the number of fonts loaded. Measure whole child lifetime and peak resident memory.
Include a wide wrapped line of short words across all eight sizes, in full and
isolated renders. Count growing prefixes independently, approach the allowance
in the timed child and test exact and one-over charges, including crop work.

## Acceptance

<!-- Result: NOT_RUN, PASS, FAIL, BLOCKED or NOT_APPLICABLE; evidence in Check or below. -->

| Item | Proves | Check | Attempts | Result |
|------|--------|-------|----------|--------|
| A1 | P1.B-15, Q-02 | Ownership and coverage controls | 0 | NOT_RUN |
| A2 | Q-01, P1.B-16 | Independent contrast, badge and font controls | 0 | NOT_RUN |
| A3 | Q-01, Q-02 | Safe zone, report and precedence controls | 0 | NOT_RUN |
| A4 | Q-03, Q-04 | Work-bound child, boundaries and unchanged inputs | 0 | NOT_RUN |

## State

**Step**: approach
**Waiting on**: owner: T011
**Next**: Resolve IN-7516d5d6518a r1, then review the whole design correction on
`053-vector-legibility` ([#48](https://github.com/pevyhlas/agentgraphicdesign/pull/48))
before implementation. Initial [review](https://github.com/pevyhlas/agentgraphicdesign/pull/48#issuecomment-8315831203):
three blockers, zero correction rounds submitted of three. No holds. Standing
authority through .20 per 048; all gates apply. No release or operations change.

### Colour stability decision

The proposed mean conflicts with D-26's ±1 channel promise. A half-pixel shift
of two bars changed the mean from 170 to 255 and reversed the 3:1 result.
Skia and the same cutoff lose the narrow bar even with accurate colour conversion.
Recommend measuring each delivered raster, stating the limitation and testing ±1
on uniform controls with stable peak opacity. Alternatively withhold scores unless
stability is established. This reduces useful coverage of gradients and groups.
No relaxation is assumed.
<!-- Verdicts live in publisher-authored PR reviews, never in this record (workflows/review.md). -->
