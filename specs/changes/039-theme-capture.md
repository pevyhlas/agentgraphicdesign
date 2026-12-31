# Change: Rebuild only affected theme variants and compare browser RGB captures with focused agent guidance

**Opened**: 2026-12-31

**Parts**: P1, P4

**Journeys**: J-01, J-02, J-03, J-05

**Tags**:

**Tier**: T3

**Parent**: none

<!-- For a decision delivery carrier only: **Implements**: specs/changes/<change-id>.md#Tasks T003 -->

## Intent

Owner, 31 December 2026: “& I want to also continue with fine-grained theme invalidation and other things in the queue”.
An agent changing a hover color needs to rebuild and review just the affected states.
The installed preview rebuilt 48 images for a change that left 24 identical.
Browser screenshots are commonly opaque RGB PNGs; accepting these for comparison
removes a conversion step. Leave live website and game integrations to their owners.

## Spec edits

| Level | ID | Edit | Note |
|-------|----|------|------|
| L1 | semantic-authoring | distinguish edit guards, render dependencies and capture evidence | R-14 |
| L2 | P1.2, P4 | theme change and browser screenshot workflow | Q-01, Q-02 |

## Bounds

- C-01, C-03, C-04, C-08: managed Core paths, no new dependency, synthetic tests and both adapters.
- C-09, C-11, Q-01 to Q-05: retain project v1 index, producer stamps, full validation,
  guarded edits, budgets and proof profiles. No platform promotion.
- Others in scope: hold.

<!-- For delegated delivery, see Delivery paths, Stays owner and Escalate if in workflows/review.md#approval-and-delegated-delivery. -->

## Approach

Recompile selected designs before reuse. Keep full theme bytes in design revisions,
waivers and in-process cache keys. For persistent semantic PNG identity keep conservative
non-theme inputs (source, system, asset pins, exceptions), variant and producer settings.
Replace only the theme digest with a deterministic fingerprint of effective compiled
bindings per keyed slot, including resolved alias colors, spacing, radius and type metrics.
Bind actual effective values even for implicit, inherited or variant styles. Keep full
file and token dependencies in inspect/impact. File impact is conservative; pinned
diff is the precise rebuild plan. Invalid unused bindings still fail. Native sources,
prior index pinning, PNG verification and cold parity remain unchanged.

Extend only screenshot comparison to noninterlaced RGB8 PNG. Use the same structural
checks and bounded decoder with three-byte filter stride, reserve RGBA output before
allocation, expand each reconstructed row to opaque RGBA before hashing/comparing.
Keep existing cancellation, budget and metadata rules including exact channel counts
for sBIT. Reject transparency chunks, palette, 16-bit, interlacing and invalid streams.
Preserve RGBA-only contracts for artifact verification, native import and motion.
Add focused offline web guidance using existing operations; no browser, network or site edits.

## Tasks

## Checks

Full design, architecture, input safety, code, tests, licensing, operations and agent review.

## Acceptance

<!-- Result: NOT_RUN, PASS, FAIL, BLOCKED or NOT_APPLICABLE; evidence in Check or below. -->

| Item | Proves | Check | Attempts | Result |
|------|--------|-------|----------|--------|
| A1 | R-14, Q-01, Q-04 | ProjectTests and 48-output pinned build versus cold | 1 | PASS |
| A2 | Q-02, Q-03 | PngRgbaVerifierTests, MotionPublicationTests, 11 RGB pairs and alpha control | 1 | PASS |
| A3 | C-04 | installed CLI and MCP examples, full tracked-source bundle; final CI separate | 1 | PASS |

Linux x64, SDK 10.0.113 at 60672bd: 3,769 source tests and 115 installed checks passed.
Both tools agreed on the 24 changed products and all 11 screenshot measurements.
All five selective generations matched cold PNGs and index bytes.
Evidence and required CI: [PR 34](https://github.com/pevyhlas/agentgraphicdesign/pull/34).

## State

**Step**: review
**Waiting on**: final independent review and required CI
**Next**: Close for review on branch 039-theme-capture, PR 34. Owner authorized
merge with only the separate owner review waived for this PR. No fix rounds used.
Experimental.3 remains published unchanged. No new release or consumer changes.
<!-- Keep remaining obligations here. Link evidence; don't transcribe the PR timeline. -->
<!-- Set Step to specified for a spec-only PR that leaves delivery tasks open (workflows/change.md). -->
<!-- For a T3 spec record newly delegating delivery: **Feature status**: pending -->
<!-- Outcome checkpoint format: .prdkit/scripts/bash/outcome-checkpoint.md -->
<!-- Verdicts live in publisher-authored PR reviews, never in this record (workflows/review.md). -->
