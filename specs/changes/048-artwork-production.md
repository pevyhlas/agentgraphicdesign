# Change: Coordinate reusable artwork through verified production handoff after experimental.15

**Opened**: 2027-01-01

**Parts**: P1, P1.1, P1.2, P4

**Journeys**: J-01, J-02, J-03, J-04, J-05, J-06, J-08

**Tags**: artwork, production

**Tier**: T3

**Parent**: none

<!-- For a decision delivery carrier only: **Implements**: specs/changes/<change-id>.md#Tasks T003 -->

## Intent

An agent should be able to revise a shared illustration once, review the affected layouts,
animate it, package its variants and trace selected renders to the files the project approved.
Owner, 2027-01-01, art tools conversation on the proposed roadmap:

> lets do release and then proceed with .16 and .17. and .18 and .19

> and .20

> approved, please continue - also follow the same rules, consider all in plan approved and you can merge once green.

Release experimental.15 first. Each subsequent milestone needs its own design, delivery
and review. The [owner review](https://github.com/pevyhlas/agentgraphicdesign/pull/42#pullrequestreview-6583507022)
resolved IN-ba48a8633a14 r1. The planned work and green merges are authorized under
existing policy. Keep publication decisions separate from integration.

Owner, 2027-01-01, art tools conversation after #43, through 2027-01-02 14:05 UTC:

> I grant approval for next 24h for the discussed work, merge them once green

## Spec edits

| Level | ID | Edit | Note |
|-------|----|------|------|
| L0 | R-03, R-05, R-09, R-11 through R-14 | none | Existing iteration and production goals |
| L1, L2 | P1, P1.1, P1.2, P4 | in each delivery | Keep unbuilt contracts out of the shipped guide |
| L1, L2 | R-14, P1.1.B-01, P1.2.B-01, P4.B-02 | T002: optional themed pins and guarded replacement | Additive semantic asset map |

## Bounds

- C-03, C-04: use the same .NET implementation for CLI and MCP with packaged guidance.
- C-06, Q-01, Q-04: preserve editable files and untouched bytes. Require guarded writes
  and compare incremental results with a clean build.
- C-07, C-08, C-10: use synthetic public fixtures and isolated private trials. No producer
  launch in AGD, worker changes, consumer adoption or private payloads in releases.
- C-09: review each syntax or format increment before building. Keep native domains distinct.
- C-11, Q-05: qualify Linux x64; retain separate platform prerequisites.
- Q-02, Q-03: bound reads, decoding, expansion and writes. Report missing evidence and
  keep visual judgment, pin checks and provenance claims separate.
- Others in scope: hold.

<!-- For delegated delivery, see Delivery paths, Stays owner and Escalate if in workflows/review.md#approval-and-delegated-delivery. -->

## Approach

Build on [semantic authoring](../architecture/semantic-authoring.md) and
[film artwork](../architecture/film.md#artwork-and-viewing-size). The existing project
already expands theme and state combinations. Film definitions are local to one timeline.
First prove cross-file reuse and targeted editing. Carry the same edited example into the
gallery and later delivery trials. Preserve the replaceable syntax, compiler and engine split.

T002 baseline: `82eadeb`. Extend the [sibling map](../architecture/semantic-authoring.md#replaceable-artwork-producers)
for authored, test and project cases. Keep broad selectors and permit exact impact across
libraries. Inspect, preview and edit one existing pin. Add entries directly in the file.
Keep film unchanged.

| Candidate | Outcome and existing work | Dependency |
|-----------|---------------------------|------------|
| .16 | Shared artwork library, theme variants and guarded edits. Trace exact uses across two sources, including an override. | Public .15 verified |
| .17 | [049](049-layout-review.md): compare typography and layout by key, theme, state and width. Planning, no PR. | .16 edit trial |
| .18 | Reuse illustrations across sprite cels and edit raster layers. Review linked exposures, frame timing and standalone stills using the [motion engine](../parts/p1-core-engine/motion.md). | .17 review trial |
| .19 | Optical masters, platform targets and deterministic kits. Reconcile [013](013-brand-workflow-uptake.md) S06–S09 and D-22 through D-25, including their prerequisites, before opening those deliveries. | .18 assets and required review, geometry and platform work |
| .20 | Compose verified 2D and external 3D outputs using the same asset slots. Trace descriptor and media digests to project-approved pins. Coordinate [014](014-full-editor-domains.md). | .19 inventory |

## Tasks

- [ ] T003 Compare the affected layouts at viewing size; T002; A3
- [ ] T004 Animate a reusable illustration and edit its still layers; T003; A4
- [ ] T005 Produce and verify a family of platform assets; T004 and 013 prerequisites; A5
- [ ] T006 Substitute an external producer and verify the handoff; T005; A6

## Checks

Use fresh installations, one agent-facing example per milestone, CLI and MCP parity and
deliberately invalid inputs. Verify every publication independently.
For A2, test both directions of substitution, prefix collisions, wrong media, duplicate
members, unknown targets, unsafe paths and stale writers. Check guide and Skill against
installed experimental.16. Verify cold parity after editing each branch independently.

## Acceptance

<!-- Result: NOT_RUN, PASS, FAIL, BLOCKED or NOT_APPLICABLE; evidence in Check or below. -->

| Item | Proves | Check | Attempts | Result |
|------|--------|-------|----------|--------|
| A1 | Q-06 | [Four downloads, revision, CLI/MCP and receiver](https://github.com/pevyhlas/agentgraphicdesign/pull/42#issuecomment-8282052696) | 1 | PASS |
| A2 | R-14, Q-04 | [Installed CLI and MCP](https://github.com/pevyhlas/agentgraphicdesign/pull/43): exact impact, stale refusal, cold equality | 2 | PASS |
| A3 | R-03, R-04 | Catch narrow-width overflow and contrast regression, show repair and distinguish missing evidence | 0 | NOT_RUN |
| A4 | R-09, R-12 | Verify exact ticks, pivots, linked and independent cels, unchanged pixels outside a selection | 0 | NOT_RUN |
| A5 | R-05, R-13 | Decode packaged targets independently, verify repeatable archive, refuse altered inventory | 0 | NOT_RUN |
| A6 | R-11, Q-02 | Compare two independent producers with neither installed. Reject changed media and mismatched evidence | 0 | NOT_RUN |

## State

**Step**: build
**Waiting on**: 049 design and delivery
**Next**: Verify T003 using the integrated library. [#43 owner review](https://github.com/pevyhlas/agentgraphicdesign/pull/43#pullrequestreview-6583782929)
resolved IN-025309b3c585 r1. Keep independent reviews, CI and host protections.
**Evidence**: A2 passed on `13b32f8` and after the first review correction on `a60f345`.
Each pin changed four outputs and reused four. Both incremental builds matched cold builds.

### Outcome checkpoint
**Outcome**: Owner direction above. Public preview, one editable source through review and verified production.
**Milestone**: A3. Compare the affected layouts across themes, states and widths.
**Critical path**: #43 integrated at `950ca9f`. Complete T003 through T006 in order.
**Allocation**: One sequential delivery at a time from 2027-01-01. No additional spending or deadline authorized.
**Progress**: Public .15 verified. Installed .16 edits verified. [Design review](https://github.com/pevyhlas/agentgraphicdesign/pull/43#issuecomment-8281956346).
**No-progress changes**: 0
**Progress limit**: 3
**Selection**: T003 uses the A2 example for visual review. Defer consumer and worker changes.
<!-- Verdicts live in publisher-authored PR reviews, never in this record (workflows/review.md). -->
