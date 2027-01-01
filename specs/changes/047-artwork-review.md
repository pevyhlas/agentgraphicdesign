# Change: Reuse named artwork across film overlays and review legibility on decoded frames at intended viewing sizes

**Opened**: 2027-01-01

**Parts**: P1, P1.1, P1.2, P4

**Journeys**: J-01, J-02, J-03

**Tags**:

**Tier**: T3

**Parent**: none

<!-- For a decision delivery carrier only: **Implements**: specs/changes/<change-id>.md#Tasks T003 -->

## Intent

Agents repeating visual treatments need one definition with explicit consumers.
An editor needs to inspect local clarity at the intended viewing width even
when the overall frame has high contrast. Extend the existing film workflow;
leave general document galleries and runtime capture matrices independent.

## Spec edits

| Level | ID | Edit | Note |
|-------|----|------|------|
| L1 | film | Shared plates and viewing-size evidence | Additive film v1 |
| L2 | P1.2.B-02, P4.B-02 | Bind once and expose the same diagnostics | No new transport |

## Bounds

- C-03, C-04, C-07, C-08: in-process .NET Core, packaged Skills, external pins and decoder. No producer execution, assets or host fonts.
- C-09, Q-01, Q-02: opt-in additions. Preserve inline rendering, compare at full resolution, label viewing-size metrics advisory. No OCR, accessibility or artistic approval.
- Q-03, Q-04: bind before slicing, charge existing limits per use. At most eight samples and eight regions, no enlargement, bounded integer pixels and fresh atomic output. Preserve cancellation and confinement.
- Others in scope: hold.

<!-- For delegated delivery, see Delivery paths, Stays owner and Escalate if in workflows/review.md#approval-and-delegated-delivery. -->

## Approach

Use an optional local map of named artwork on film source instead of
duplicating pinned images, sequences or generated graphics. No new file
resolver. Each reference keeps its timing, geometry, movement and anchor;
only title text can be substituted. Report consumers in overlay order.
Resolve to ordinary layers before validation and fingerprinting.

On assess accept an optional viewing width, explicit absolute samples
and named canvas regions. Emit a single vertical PNG of decoded views
and keyed report rows including offsets, projected size, regional luma
spread and title size and reading rate. Use a deterministic box average
and percentile spread to reduce isolated outlier influence. Prefer fixed
screen coordinates over estimating text position through camera motion.
No new verdict threshold. Keep evidence in assessment.json on disk and
return compact counts. Prepare experimental.15 packages for isolated trials.

## Tasks

- [ ] T001 Bind named artwork and expose consumers; current film plan; A1
- [ ] T002 Produce viewing-size and local clarity evidence; T001; A2
- [ ] T003 Teach and verify both installed tools; T001 and T002; A3

<!-- Example (optional part ID): - [ ] (P2.1) T003 <outcome; dependency; check name>
Delete the line in the PR that delivers it; do not check it off. -->

## Checks

Review design before implementation. Full independent implementation
and architecture reviews, required CI, release bundle and private trial.

## Acceptance

<!-- Result: NOT_RUN, PASS, FAIL, BLOCKED or NOT_APPLICABLE; evidence in Check or below. -->

| Item | Proves | Check | Attempts | Result |
|------|--------|-------|----------|--------|
| A1 | P1.2.B-02, Q-01 | Inline parity, consumers, text overrides, invalid references, charged expansion, targeted reuse and cold equality | 0 | NOT_RUN |
| A2 | Q-02, Q-03, Q-04 | Check view pixels and mapping, low local contrast against global extremes, title rate and size, bounded refusal with no partial output, preserved loss verdict | 0 | NOT_RUN |
| A3 | P4.B-02, R-03 | Linux installed CLI and MCP guide and payload parity, theme regression, private decoded HD trial, unchanged media after factoring artwork | 0 | NOT_RUN |

## State

**Step**: design
**Waiting on**: independent design review
**Next**: T001 on 047-artwork-review. Branch and PR per standing policy. Integration gated separately. No release or adoption.
<!-- Keep remaining obligations here. Link evidence; don't transcribe the PR timeline. -->
<!-- Set Step to specified for a spec-only PR that leaves delivery tasks open (workflows/change.md). -->
<!-- For a T3 spec record newly delegating delivery: **Feature status**: pending -->
<!-- Outcome checkpoint format: .prdkit/scripts/bash/outcome-checkpoint.md -->
<!-- Verdicts live in publisher-authored PR reviews, never in this record (workflows/review.md). -->
