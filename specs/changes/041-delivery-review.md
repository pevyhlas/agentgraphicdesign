# Change: Review delivered artwork in an offline gallery, measure legibility and reuse unaffected component and image targets

**Opened**: 2026-12-31

**Parts**: P1, P4

**Journeys**: J-01, J-02, J-03, J-05

**Tags**:

**Tier**: T3

**Parent**: none

<!-- For a decision delivery carrier only: **Implements**: specs/changes/<change-id>.md#Tasks T003 -->

## Intent

Owner on 31 December 2026: “yeah, lets continue with all of that for 4, and 5.”
Experimental.5: reduce rerenders after changing shared styles or one pin.
Make the rendered delivery easy to inspect offline. Flag disappearing details,
thin strokes, narrow gaps and poor contrast before human review.

## Spec edits

| Level | ID | Edit | Note |
|-------|----|------|------|
| L1 | semantic-authoring | bind only the effective project render dependencies | R-14 |
| L2 | P1, P4 | offline rendered delivery gallery and silhouette measurements | Q-02 |

## Bounds

- Q-01–06: validate before reuse, compare fresh outputs, deterministic bounded
  measurements with explicit limits, checked fresh directories only.
- C-01–11: existing managed engine and codecs, no new dependencies, URLs,
  active scripts, servers, consumer or worker edits. Additive delivery v1 options.
- Others in scope: hold.

<!-- For delegated delivery, see Delivery paths, Stays owner and Escalate if in workflows/review.md#approval-and-delegated-delivery. -->

## Approach

Base 040-delivery-boards implementation 378731b, integrate only after its
review and merge. Use the existing typed language, compilation and engine.
Project product keys include source, exceptions, resolved properties and bounds,
used artwork pins and producer identity. Exclude unrelated system definitions
and unrelated asset records. Retain complete source and dependency revisions
for edits and evaluations. Keep validation first and impact conservative.

On `.delivery.json` check/export add an optional gallery title and optional
analysis per named PNG rendition group. HTML is static UTF-8 with escaped text,
strict CSP, no scripts or outside resources and only generated sibling filenames.
Include the board, files, dimensions and measurements. Fresh directories only.
Index binds generated HTML and diagnostics. Verify offline browser use locally.

Analyze actual decoded presentation PNG output across sizes with a separate
versioned raster advisory. Compare alpha silhouettes and report coverage,
8-connected islands and 4-connected holes lost against the widest rendition,
low foreground contrast over requested opaque grounds, thin foreground runs
and narrow internal gaps. Use explicit measurable thresholds and limitations
(axis-aligned spans, topology counts, no OCR or artistic score). Charge total
pixels and bound memory/work. Record unavailable evidence. Findings never
block generating the gallery. Preserve capture drift gates. Do not claim the
separate D-26 vector region, exact distance or in-place gallery contract;
012 remains open. External agent measurements and live worker feedback are
independent; use available observations and record remaining gaps.

## Tasks

- [ ] T001 Narrow project dependencies without weakening edit checks; A1.
- [ ] T002 Analyze delivered PNG families and expose legibility findings; A2.
- [ ] T003 Produce offline review galleries and verify browser behavior; A3.
- [ ] T004 Ship matching CLI/MCP discovery, guide and Skill checks; A4.

<!-- Example (optional part ID): - [ ] (P2.1) T003 <outcome; dependency; check name>
Delete the line in the PR that delivers it; do not check it off. -->

## Checks

Independent design, architecture, safety, license, code, tests and packaging.

## Acceptance

<!-- Result: NOT_RUN, PASS, FAIL, BLOCKED or NOT_APPLICABLE; evidence in Check or below. -->

| Item | Proves | Check | Attempts | Result |
|------|--------|-------|----------|--------|
| A1 | R-14, Q-01 | unused input, shadowing, stale edits, fresh PNG and index parity | 0 | NOT_RUN |
| A2 | Q-02, Q-03 | known contrast, topology and width fixtures, limits and failure cases | 0 | NOT_RUN |
| A3 | Q-04 | deterministic safe HTML, offline local browser and fresh directory checks | 0 | NOT_RUN |
| A4 | C-04 | installed CLI/MCP examples and repeat exports | 0 | NOT_RUN |

## State

**Step**: design
**Waiting on**: nothing
**Next**: Independent design review; 041-delivery-review. No release.
<!-- Keep remaining obligations here. Link evidence; don't transcribe the PR timeline. -->
<!-- Set Step to specified for a spec-only PR that leaves delivery tasks open (workflows/change.md). -->
<!-- For a T3 spec record newly delegating delivery: **Feature status**: pending -->
<!-- Outcome checkpoint format: .prdkit/scripts/bash/outcome-checkpoint.md -->
<!-- Verdicts live in publisher-authored PR reviews, never in this record (workflows/review.md). -->
