# Change: Animate reusable illustrations, adjust selected raster regions and review exact exposure changes

**Opened**: 2027-01-01

**Parts**: P1, P4

**Journeys**: J-06, J-08

**Tags**: artwork, motion

**Tier**: T3

**Parent**: 048-artwork-production

## Intent

For experimental.18, let an agent revise one illustration used by several sprite
cels, then adjust a region of just one cel and retime one exposure. Keep layered
still art independently editable. Carry the [A3 marks](https://github.com/pevyhlas/agentgraphicdesign/pull/44#issuecomment-8288460357)
through [048 T004/A4](048-artwork-production.md#outcome-checkpoint).
This advances [014](014-full-editor-domains.md) R-09 and R-12. Its other work,
including tiles, external admission and interchange, stays open.

## Spec edits

| Level | ID | Edit | Note |
|-------|----|------|------|
| L0 | R-03, R-09, R-12 | none | Existing bounded editing and motion goals |
| L2 | P1, P4.B-02 | Extend [motion](../parts/p1-core-engine/motion.md) and discovery in delivery | C-09, D-04 |

## Bounds

- C-01, C-03, C-04: existing .NET Core service, shared by CLI and MCP. No dependencies.
- C-06, C-09, Q-04: strict additive experimental JSON v1, single guarded source,
  exact edits, derived files in a fresh directory. Architecture review before build.
- C-07, C-08, C-10: synthetic public fixtures only. No worker, producer launch or adoption.
- C-11, Q-05: Linux x64; no platform or service expansion.
- Q-01, Q-02, Q-03: integer samples and ticks, bounded expansion and explicit evidence.
- Others in scope: hold.

## Approach

Baseline `f4a9784`. Extend the D-04 domains over existing native Q24 evaluation.
Keep old inputs and their pixels. Earlier strict readers reject new fields. No
vector format, semantic language, external artifact descriptor or MCP protocol change.

### Illustration and cel identity

Optional sprite `illustrations` contains up to 64 uniquely keyed standalone artworks.
Only a cel can add `base:{"key":"mark","offset":[-6,4]}`. Resolve one level
by exact key; refuse missing, duplicate and nested definitions, including unused
ones. A base occupies one of 16 native layers, leaving 0–15 local layers. Still and definition need 1–16
paint layers. Cel canvas dimensions still agree; an illustration can differ.
Integer offsets in ±2048 translate from the illustration origin to the cel's
top left, clipping to the cel. Cache the flattened RGBA8 base by key within
one source revision. Place it under local paint at unit opacity. Separate keys
retain distinct edit identity even when pixels match. Repeating a cel links it.

### Regional adjustments

Optional `adjustments` on any artwork, including a cel, lists up to 16 ordered
steps after compositing. Each has a unique `key`, `rect` in existing paint
coordinates, `filter` (`invert` or `grayscale`) and optional `visible` default true.
Clip half-open rectangles to the artwork. Use the existing stamp filter equations
on visible straight RGBA8 samples, preserving alpha, transparent pixels and every
outside byte. Overlaps see preceding results. Hide or replace a step to undo it.
Keep stamp filters separate. Validate before drawing even when hidden or unselected.
Charge the existing 32 million pixel budget for all paint, each definition once,
each base placement and each adjustment at full destination area. Retain the
256 KiB source cap, sheet and frame limits. Check cancellation during evaluation.

### Editing and review

Add `illustration` replacement at `illustrations.key` and `adjustment` at
`cel.adjustments.key` (or `artworkKey.adjustments.key` for a still). Replace
whole definitions or cels to add or remove steps. Match keys exactly. Reject
overlapping paths in either order. Keep the existing 32-edit limit, full-source
revision check and untouched source bytes. No file discovery or write-through
to an external still. Separate before and after caches.

Report the definition keys, placements, adjustment keys and all clip/frame uses
of each linked cel without rendering unselected clips. Keep the selected timeline's
pixel deltas and exact current start and duration. For matched frames report
previous start, duration, cel, pivot and sockets, even on a single-frame target.
Preserve new/removed frame evidence and the existing onion, sheet and verified
payload semantics. Keep edit-only metadata out of exports. Measure the serialized
report including both MCP text copies before writes; cap it at 512 KiB with
the existing separate bounded thumbnail. Publish no partial result on failure.

## Tasks

- [ ] T001 Share illustrations and review exposure timing; 048 A3 integration and design review; A1
- [ ] T002 Adjust selected regions in stills and cels with guarded edits; T001; A2
- [ ] T003 Demonstrate discovery, installed parity and verified export; T002; A3

## Checks

Use the reviewed marks, an unrelated clip and the original pulse sprite. Verify
both fresh packages, CLI and real MCP wire, `design guide motion`, `agd-motion`
and capability discovery. Test partially transparent paint, repeated exposures,
clipped and overlapping adjustments, cancellation, stale writes, duplicate keys,
conflicting edits, fractional ticks, work limits and publication refusal.
Compare two cold exports and independently decode sheet, padding and payload.

## Acceptance

<!-- Result: NOT_RUN, PASS, FAIL, BLOCKED or NOT_APPLICABLE; evidence in Check or below. -->

| Item | Proves | Check | Attempts | Result |
|------|--------|-------|----------|--------|
| A1 | R-09, Q-01 | Three shared changes: 2417/2377/2417 pixels; retime 6 to 11 ticks, next start 21 to 26, no pixel change | 2 | PASS |
| A2 | R-12, Q-04 | Change only 823 active pixels; verify alpha, outside samples, independent still and unrelated bytes | 2 | PASS |
| A3 | R-03, Q-02, Q-03 | Installed parity, Skill, exact sheet, pivots, sockets, deduplication and refusal controls | 2 | PASS |

## State

**Step**: review
**Waiting on**: final review and CI
**Next**: Close for final review on [#45](https://github.com/pevyhlas/agentgraphicdesign/pull/45).
Fresh Linux x64 CLI/MCP at `c46d907` matched all A1 and A2 controls. An oversized
report refused the save and the focused retry succeeded. A3 failed: exhausted
paint, placement and adjustment budgets returned `INVALID_ARGUMENTS` on both tools.
On `161e670` both fresh installs returned `RESOURCE_LIMIT` with unchanged bytes
for all three cases and refused an oversized unselected sheet before creation.
All 96 trial files other than the setup request matched the first run. Authority in 048.
