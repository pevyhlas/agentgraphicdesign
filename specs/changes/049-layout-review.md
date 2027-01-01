# Change: Compare authored layouts across widths, themes and states with keyed typography and layout findings

**Opened**: 2027-01-01

**Parts**: P1, P1.2, P4

**Journeys**: J-01, J-02, J-05

**Tags**: artwork, layout, review

**Tier**: T3

**Parent**: 048-artwork-production

<!-- For a decision delivery carrier only: **Implements**: specs/changes/<change-id>.md#Tasks T003 -->

## Intent

An agent reviewing the [shared artwork edit](048-artwork-production.md) needs to see
both layouts, which key failed at which width, theme or state, and whether a repair
worked. A maintainer needs to review the images offline. This is T003/A3 of 048.

## Spec edits

| Level | ID | Edit | Note |
|-------|----|------|------|
| L0 | R-03, R-04, R-14 | none | Existing semantic iteration and review goals |
| L1 | Semantic authoring | propose paired cases | Preserve capture matrix and vector review |
| L2 | P1.2.B-02, P4.B-02, P4.B-06 | propose keyed gallery | Same Core verdicts on CLI and MCP |

## Bounds

- C-01, C-03, C-04: existing .NET renderer, packaged fonts, one Core operation on both surfaces.
- C-02, C-06, C-07, C-08, C-10: local snapshots, synthetic trials, no producer launch,
  consumer changes, external resources or absolute paths in reports.
- C-09: review the additive gallery contract before implementation. Keep sources unchanged.
- C-11, Q-05: qualify Linux x64. Keep platform gates and the unqualified macOS limits.
- Q-01, Q-02: deterministic ordering. Separate observed changes, missing evidence,
  measured failures and visual judgment. Keep exceptions visible.
- Q-03, Q-04: shared input and rendering budgets, escaped output and fresh guarded publication.
- Q-06: installed-package checks and versioned discovery. Publication needs separate confirmation.
- Others in scope: hold.

<!-- For delegated delivery, see Delivery paths, Stays owner and Escalate if in workflows/review.md#approval-and-delegated-delivery. -->

## Approach

Integrated baseline: [#43](https://github.com/pevyhlas/agentgraphicdesign/pull/43) at
`950ca9f`. Its tree matches the tested `35d5131`.
Use [paired semantic cases](../parts/p1.2-compiler.md#theme-review).
This leaves the [012](012-review-analysis.md) vector-reference compositor, general analysis,
regenerable galleries and tagged work-bound fixtures open under D-26. Existing `matrix`
owns pinned runtime captures. This operation compares compiled semantic sources.

Preliminary evidence: installed `a60f345` tested the A2 example on Linux x64. The
original and repaired sources passed all eight combinations. Changing a title to
`Recruitment` caused ink and overflow at 640 px only. Setting the night hover card
background to `ink.muted` caused six contrast findings on that state at each width.
These are baseline observations for the existing `test` action.

## Tasks

No open tasks. [Scope and checks](https://github.com/pevyhlas/agentgraphicdesign/pull/44).

## Checks

Use the A2 fixture at 640 and 960 px, day/night and default/hover. Exercise an
absent key, a bad digest, an exhausted contrast budget, a layout without space,
duplicate cases, path escapes, a pre-existing directory and unsafe HTML input.
Compare full-size images against independent renders. Check offline at 390 and
1440 px, native-size access and no network traffic. Preserve every source byte.

Carry the two [#43 advisories](https://github.com/pevyhlas/agentgraphicdesign/pull/43#pullrequestreview-6583704609)
into setup for the paired example. Include saving the library, supplying the PNGs and
setting a card icon in the packaged project Skill. Add a permanent border-insertion
regression: preserve theme bytes at exactly 65,536 bytes and refuse one extra byte.

## Acceptance

<!-- Result: NOT_RUN, PASS, FAIL, BLOCKED or NOT_APPLICABLE; evidence in Check or below. -->

| Item | Proves | Check | Attempts | Result |
|------|--------|-------|----------|--------|
| A1 | R-03, P1.2.B-02 | Verify affected keys, measured regressions and fixes in eight pairs | 2 | PASS |
| A2 | Q-02, Q-03, Q-04 | Open the gallery offline, distinguish gaps and refuse unsafe output | 2 | PASS |
| A3 | R-04, R-14, P4.B-02 | Match fresh CLI and MCP reports, hashes and guide example | 2 | PASS |

[Installed evidence](https://github.com/pevyhlas/agentgraphicdesign/pull/44) for
`7599258` on Linux x64: 20 findings added then resolved, 32 exact image matches,
two offline sizes, five refusals, unchanged sources and matching CLI and MCP files.
[CI](https://github.com/pevyhlas/agentgraphicdesign/actions/runs/53152741698)
passed required checks and platform P0. No new advisory failures relative to main.

## State

**Step**: closing
**Waiting on**: final review and CI
**Next**: Close before final review. Two review fix rounds used.
[Baseline `7fc0035` and controls](https://github.com/pevyhlas/agentgraphicdesign/pull/44):
the first installed comparison differed at 960 px. A detached
native save rounds an icon offset from 97⅓ to 97.3333. Recomputing its exact position
matched all eligible project exports. Retain the rounded renders as separate controls.
<!-- Keep remaining obligations here. Link evidence; don't transcribe the PR timeline. -->
<!-- Set Step to specified for a spec-only PR that leaves delivery tasks open (workflows/change.md). -->
<!-- For a T3 spec record newly delegating delivery: **Feature status**: pending -->
<!-- Outcome checkpoint format: .prdkit/scripts/bash/outcome-checkpoint.md -->
<!-- Verdicts live in publisher-authored PR reviews, never in this record (workflows/review.md). -->
