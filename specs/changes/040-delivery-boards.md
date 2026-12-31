# Change: Deliver responsive artwork, bounded collections and visual comparison matrices from shared recipes

**Opened**: 2026-12-31

**Parts**: P1, P4

**Journeys**: J-01, J-02, J-03, J-05

**Tags**:

**Tier**: T3

**Parent**: none

<!-- For a decision delivery carrier only: **Implements**: specs/changes/<change-id>.md#Tasks T003 -->

## Intent

Owner, 31 December 2026: “yeah, lets continue with all of that for 4, and 5.”
Experimental.4: replace repeated image scripts for site and game art. Keep authored
layers, web sizes and comparisons reviewable. Leave consumer projects untouched.

## Spec edits

| Level | ID | Edit | Note |
|-------|----|------|------|
| L1 | semantic-authoring | offline delivery recipes and comparison boards | R-14 |
| L2 | P1.2, P4 | share the production loop and its limits across adapters | C-04 |

## Bounds

- C-01, C-03, C-04, C-06–09: managed Core over project files, existing Skia encoding,
  no new packages, runtime, browser access or consumer-specific code. New v1 recipe.
- Q-01–06: validate bounds, pins and paths before use, check staged bytes, publish
  into a fresh directory. Keep platform, release, native and external-artifact rules.
- Others in scope: hold.

<!-- For delegated delivery, see Delivery paths, Stays owner and Escalate if in workflows/review.md#approval-and-delegated-delivery. -->

## Approach

The shared design service reads strict project-owned .delivery.json v1. Use pinned
RGBA8 PNG layers from any producer, optional transparent trim, padding, focal point,
placement and contain, cover or circular fit. Render a composition with source-over,
then generate named responsive widths, format/quality, social and square icon sets,
and report dimensions, digests, srcset and CSS image-set. Require opaque JPEG.
Core owns the recipe and geometry, Skia the presentation sampling and encoding.
Do not change native layered compositor, artifact trust, import or verification.

Compare supplied PNGs by labelled row, size, background and nearest zoom on one
board. Measure paired reference/actual screenshot rows with case names (viewport,
theme and zoom) independently. This is a delivery review for rendered images,
separate from D-26 vector reference and gallery tasks. Keep full validation,
deterministic ordering, bounded bytes, pixels and work, exact case-sensitive names,
portable paths, no links and fresh output. No automatic artistic approval.

Extend v1 manifests to 512 document occurrences with all existing aggregate limits
and 256 members per sprite. Verify the observed 295-item case and refusal at 513.
Preserve the 512-output project route with independent prior index pinning.

## Tasks

- [ ] T001 Compose pinned layers and emit responsive outputs and handoff data; A1.
- [ ] T002 Build visual matrices and compare supplied screenshot pairs; A2.
- [ ] T003 Support large bounded manifests and verify unchanged project reuse; A3.
- [ ] T004 Package focused examples, matching Skills, CLI and MCP verification; A4.

<!-- Example (optional part ID): - [ ] (P2.1) T003 <outcome; dependency; check name>
Delete the line in the PR that delivers it; do not check it off. -->

## Checks

Independent design, code, architecture, safety, license, operations and verification.

## Acceptance

<!-- Result: NOT_RUN, PASS, FAIL, BLOCKED or NOT_APPLICABLE; evidence in Check or below. -->

| Item | Proves | Check | Attempts | Result |
|------|--------|-------|----------|--------|
| A1 | R-14, Q-01, Q-02 | Linux 378731b repeat parity, eight responsive WebPs, three circular composites; focused quality and focus tests | 2 | PASS |
| A2 | Q-02–04 | Four screenshot pairs; matrix zoom, hidden RGB, limits and publication fixtures after correcting hidden pixel input | 2 | PASS |
| A3 | Q-03 | 295 unchanged files in one manifest, 512/513 limit, 510 reused with exact cold parity | 1 | PASS |
| A4 | C-04 | 378731b: 3,782 Linux tests and 117 installed checks. Portability inventory corrected and rechecked locally | 2 | PASS |

## State

**Step**: review
**Waiting on**: final independent review and CI
**Next**: Close for review of [PR 35](https://github.com/pevyhlas/agentgraphicdesign/pull/35). No release authorization.
<!-- Keep remaining obligations here. Link evidence; don't transcribe the PR timeline. -->
<!-- Set Step to specified for a spec-only PR that leaves delivery tasks open (workflows/change.md). -->
<!-- For a T3 spec record newly delegating delivery: **Feature status**: pending -->
<!-- Outcome checkpoint format: .prdkit/scripts/bash/outcome-checkpoint.md -->
<!-- Verdicts live in publisher-authored PR reviews, never in this record (workflows/review.md). -->
