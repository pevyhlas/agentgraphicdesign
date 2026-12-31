# Change: Author and rebuild asset families from shared design systems, track impact and evaluate captures with offline agent guidance

**Opened**: 2026-12-31

**Parts**: P1, P4

**Journeys**: J-01, J-02, J-03, J-05

**Tags**:

**Tier**: T3

**Parent**: none

<!-- For a decision delivery carrier only: **Implements**: specs/changes/<change-id>.md#Tasks T003 -->

## Intent

Owner, 31 December 2026: “lets go with high confidence items and deliver them, then re-evaluate”.
Give an agent an offline route from project discovery to reviewed, reproducible PNGs.
External consumer tests continue separately. No consumer edits or publication.

## Spec edits

| Level | ID | Edit | Note |
|-------|----|------|------|
| L1 | semantic-authoring | project composition, dependency identity | R-14 |
| L2 | P1, P4 | projects, captures and offline topics | agent workflows |

## Bounds

- C-01, C-03, C-04: .NET Core contracts shared by CLI and MCP. No new dependencies.
- C-09, C-11, Q-01 to Q-05: separate strict v1 project; bounded local files and expansion; fresh output only.
- Others in scope: hold.

<!-- For delegated delivery, see Delivery paths, Stays owner and Escalate if in workflows/review.md#approval-and-delegated-delivery. -->

## Approach

Design actions over an explicit .project.json. A family maps subjects to standalone
native .agd.json or .design.json sources and names variants (optional theme/state for
semantic inputs), integer scales and optional four-edge slice metadata. Stable
family.subject.variant.scale paths; detect aliases, cap expansion, charge total pixels
and bytes before publication. Sibling .system.json libraries provide shared card definitions
to semantic documents; existing theme files provide shared tokens. Preserve source edits
and include library content in guarded revisions. No global mutable library.

Inspect and query impact by dependency or qualified output prefix. Plan, diff and build
with a target filter. Explicit previous immutable output tree supplies a persistent cache:
require the index SHA-256 retained independently from the earlier successful build
for both diff and reuse. Reject a mismatched index before reading entries. Without
a prior tree and pin build cold. Derive filenames from current targets, check content
keys (inputs, settings and renderer identity), verify PNG digests and size
before reuse; missing or damaged entries rebuild and diff reports damage. No hostile
concurrent mutation. Stage a complete selected set and index, move to fresh directory.
Keep existing manifests and cold rendering as oracle. No hidden file scans or deletion.

Evaluate supplied PNG captures against same-size references using existing bounded decoder,
named rectangles and channel/pixel thresholds. Emit localized measurements, optional crop,
actionable findings, and explicit limits on subjective conclusions. Offline guides expose
topic index, examples, check and repair loop and packaged Skills.

## Tasks

- [ ] T001 Share definitions, discover projects and trace affected outputs; A1.
- [ ] T002 Expand families, build and reuse selected PNGs with slice metadata; A1.
- [ ] T003 Evaluate runtime evidence with localized findings; A2.
- [ ] T004 Deliver discoverable CLI and MCP workflows with executable examples; A3.

<!-- Example (optional part ID): - [ ] (P2.1) T003 <outcome; dependency; check name>
Delete the line in the PR that delivers it; do not check it off. -->

## Checks

Full lenses: architecture, code, tests, security, license and packaging. Linux x64; no platform promotion.

## Acceptance

<!-- Result: NOT_RUN, PASS, FAIL, BLOCKED or NOT_APPLICABLE; evidence in Check or below. -->

| Item | Proves | Check | Attempts | Result |
|------|--------|-------|----------|--------|
| A1 | R-14, Q-01 | multi-source impact, cold parity, invalidation, paired PNG/index substitution, bounds, unsafe paths | 0 | NOT_RUN |
| A2 | Q-02 | known delta, tolerance, crop and refusal controls | 0 | NOT_RUN |
| A3 | C-04 | CLI/MCP discovery, installed examples and required CI | 0 | NOT_RUN |

## State

**Step**: design
**Waiting on**: nothing
**Next**: Independent design review. Branch 038-project-production; PR authorized by policy.
<!-- Keep remaining obligations here. Link evidence; don't transcribe the PR timeline. -->
<!-- Set Step to specified for a spec-only PR that leaves delivery tasks open (workflows/change.md). -->
<!-- For a T3 spec record newly delegating delivery: **Feature status**: pending -->
<!-- Outcome checkpoint format: .prdkit/scripts/bash/outcome-checkpoint.md -->
<!-- Verdicts live in publisher-authored PR reviews, never in this record (workflows/review.md). -->
