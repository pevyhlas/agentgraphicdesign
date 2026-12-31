# Change: Reusable design systems, comparative review, incremental rendering, independent producer and sprite editing for experimental.2

**Opened**: 2026-12-31

**Parts**: P1, P1.1, P1.2, P4

**Journeys**: J-01, J-02, J-03, J-06, J-08

**Tags**:

**Tier**: T3

**Parent**: 014-full-editor-domains

<!-- For a decision delivery carrier only: **Implements**: specs/changes/<change-id>.md#Tasks T003 -->

## Intent

Owner, 31 December 2026: “p0 will be executed outside of here, lets continue with P1, P2 and P3 - lets do all of those and then do another release”. Public preview increment for agents; no consumer work.

## Spec edits

| Level | ID | Edit | Note |
|-------|----|------|------|
| L1 | semantic-authoring | shared source and comparison | R-14 |
| L2 | P1 | sprite format and procedural production | R-09, R-12 increment |

## Bounds

- C-01, C-03, C-07: in-process .NET without new dependencies, independent of Blender.
- C-09, C-11, Q-01 to Q-05: separate sprite source, bounded expansion and rendering, Linux-only storage, guarded writes, explicit unsupported profiles. No platform promotion.
- Others in scope: hold.

<!-- For delegated delivery, see Delivery paths, Stays owner and Escalate if in workflows/review.md#approval-and-delegated-delivery. -->

## Approach

Use local named card definitions with typed title/body/icon slots, style tokens and named states.
Instances supply values and overrides. Edit one slot or definition, preview all affected targets,
preserve unrelated bytes. Compare keyed layouts, typography, spacing and hierarchy to approved
screens with cropped evidence and explicit human judgment. Measure a synthetic repeated edit
loop before adding reuse. Bound process-local memoization by
content, renderer and layout inputs; keep cold compilation as oracle.

Independent `.art.json` v1 layered artwork with selections, bounded procedural shape/brush
commands, blend, transformations and effects; separate `.sprite.json` v1 embeds that
artwork per cel and links exposures in ordered clips with integer
ticks, directions, variants, pivots, sockets. Batch editing, guarded save, temporal comparison,
onion preview, PNG sheet with deterministic mapping and still production using the shared
provided-artifact contract. This .NET producer is the lightweight alternative to a 3D producer.
Keep output publication separate from source, fail before overwrite. Retain 014 for deeper domains.

## Tasks

- [ ] T001 Reuse named components; targeted edit tests.
- [ ] T002 Compare visuals and reuse work; cold parity tests.
- [ ] T003 Author, edit, review and deliver animated sprites and procedural artwork; round trip.
- [ ] T004 Exercise release installation, platform evidence and interoperability; package tests.

<!-- Example (optional part ID): - [ ] (P2.1) T003 <outcome; dependency; check name>
Delete the line in the PR that delivers it; do not check it off. -->

## Checks

Review against bounds, malformed and stale inputs, output and cache parity, installed workflows.

## Acceptance

<!-- Result: NOT_RUN, PASS, FAIL, BLOCKED or NOT_APPLICABLE; evidence in Check or below. -->

| Item | Proves | Check | Attempts | Result |
|------|--------|-------|----------|--------|
| A1 | R-14 | measure synthetic loop then verify edits, reference review and cold parity including invalidation and diagnostics | 0 | NOT_RUN |
| A2 | R-09, R-12 | sprite edit and export, independent artwork with no timeline, native evaluator tests | 0 | NOT_RUN |
| A3 | Q-05, Q-06 | Linux package and CI; isolated consumption of two producers' PNGs without producer execution, identical pixels versus measured change | 0 | NOT_RUN |

## State

**Step**: design
**Waiting on**: independent design review round 1 after separating artwork, adding measurement and interop criteria
**Next**: implement on 037-design-production
<!-- Keep remaining obligations here. Link evidence; don't transcribe the PR timeline. -->
<!-- Set Step to specified for a spec-only PR that leaves delivery tasks open (workflows/change.md). -->
<!-- For a T3 spec record newly delegating delivery: **Feature status**: pending -->
<!-- Outcome checkpoint format: .prdkit/scripts/bash/outcome-checkpoint.md -->
<!-- Verdicts live in publisher-authored PR reviews, never in this record (workflows/review.md). -->
