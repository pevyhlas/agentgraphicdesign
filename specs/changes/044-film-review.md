# Change: Review frame sequences and compose project-owned trailers with animated overlays and timed audio through experimental.10

**Opened**: 2026-12-31

**Parts**: P1, P1.1, P1.2, P4

**Journeys**: J-02, J-03, J-06

**Tags**: film, review

**Tier**: T3

**Parent**: none

<!-- For a decision delivery carrier only: **Implements**: specs/changes/<change-id>.md#Tasks T003 -->

## Intent

Owner, 31 December 2026, art tools conversation: “lets do all until .10”.
Review a capture sequence, author a portable cut and iterate animated
graphics with synchronized sound. Keep source, capture and acceptance with the project.

## Spec edits

| Level | ID | Edit | Note |
|-------|----|------|------|
| L1 | R-14 | project-owned film source | semantic authoring |
| L2 | P1.2.B-02, P4.B-02 | review and render | CLI and MCP |

## Bounds

- C-01 through C-04, C-07: existing .NET and Skia only. Standalone
  sequencer pilot outside the tools uses reviewed outputs, no host bridge.
- C-06, C-08 through C-11, N-04, N-05: generic pinned v1 input, project
  owns footage and effects, no game logic, new runtime or platform.
- Q-01 through Q-05: integer timing, bounded work, fidelity labels, confined
  paths, guarded fresh directory, no overwrite or partial success.
- Others in scope: hold.

<!-- For delegated delivery, see Delivery paths, Stays owner and Escalate if in workflows/review.md#approval-and-delegated-delivery. -->

## Approach

From 43fb7e5, extend DesignService instead of stretching sprite sheets
or independent matrix cells into footage. See the film contract. `.8`
review before `.9` cuts and `.10` motion. Private production trials use
copies; no live capture claim from archived frames. Compare existing
manual preparation and outputs against one operation; avoid cross-run
cache state through explicit frame ranges.

## Tasks


## Checks

Full source tests, installed smoke, limits, malformed inputs, cancellation,
adoption and doctor, CI and independent design and implementation reviews.

## Acceptance

<!-- Result: NOT_RUN, PASS, FAIL, BLOCKED or NOT_APPLICABLE; evidence in Check or below. -->

| Item | Proves | Check | Attempts | Result |
|------|--------|-------|----------|--------|
| A1 | P1.2.B-02 | FilmTests, gap refusal and 450-frame diagnostic log | 1 | PASS |
| A2 | Q-01, Q-02 | independently decoded 450 frames, 720000 PCM samples, 451 identical master files plus AVI on clean rebuild | 1 | PASS |
| A3 | Q-03, Q-04 | FilmTests, MCP confinement and 25 exact frames plus PCM through the impact | 1 | PASS |
| A4 | P4.B-02 | installed 15c44bd, 11 matching CLI/MCP indexes, 120 promotional frames | 2 | PASS |
| A5 | R-03 | five matched RGBA frames on black; six commands vs one, 0.058 vs 0.249 s | 1 | PASS |

## State

**Step**: review
**Waiting on**: independent implementation review and CI
**Next**: conditional integration only. No release or deployment.
The first package attempt caught stale version and resource inventories.
Corrected in 15c44bd. See PR for evidence and separate external encode limits.
Design round one requested camera motion, compiler seam, gap policy and exact
duration; first correction also splits the film topic from semantic authoring.
<!-- Keep remaining obligations here. Link evidence; don't transcribe the PR timeline. -->
<!-- Set Step to specified for a spec-only PR that leaves delivery tasks open (workflows/change.md). -->
<!-- For a T3 spec record newly delegating delivery: **Feature status**: pending -->
<!-- Outcome checkpoint format: .prdkit/scripts/bash/outcome-checkpoint.md -->
<!-- Verdicts live in publisher-authored PR reviews, never in this record (workflows/review.md). -->
