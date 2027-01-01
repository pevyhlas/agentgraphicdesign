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

T002 baseline: `82eadeb`. Extend the project-owned sibling map used by semantic designs.
All designs sharing the directory see the same library. Keep the existing flat default pin;
optional `themes` maps up to eight exact theme names to complete replacement pins.
No recursive selection. Use the resolved theme for authored, test and project cases.
Expose separate dependency names for default and override, with exact project impact
selection even for dotted keys. Preserve existing broad selectors. Bind full library bytes
to interactive revisions and selected pins alone to product reuse.

Inspect, preview and edit one existing slot using `design.assets.json`, a target asset
key and optionally one theme. Inspect reports available names, selection and pin metadata.
Preview and edit replace a complete pin, verifying the proposed PNG, dimensions and border
declaration. Do not copy media or infer approval. Preserve untouched tokens, including
other themes. Use the same byte, pixel, path and lock policy as semantic sources.
Structural additions stay explicit file edits. No film format changes.

| Candidate | Outcome and existing work | Dependency |
|-----------|---------------------------|------------|
| .16 | Shared artwork library, theme variants and guarded edits. Trace exact uses across two sources, including an override. | Public .15 verified |
| .17 | Compare before and after by key, theme, state and width. Show type and layout findings beside renders. Reuse existing capture evidence and reconcile [012](012-review-analysis.md). | .16 edit trial |
| .18 | Reuse illustrations across sprite cels and edit raster layers. Review linked exposures, frame timing and standalone stills using the [motion engine](../parts/p1-core-engine/motion.md). | .17 review trial |
| .19 | Optical masters, platform targets and deterministic kits. Reconcile [013](013-brand-workflow-uptake.md) S06–S09 and D-22 through D-25, including their prerequisites, before opening those deliveries. | .18 assets and required review, geometry and platform work |
| .20 | Compose verified 2D and external 3D outputs using the same asset slots. Trace descriptor and media digests to project-approved pins. Coordinate [014](014-full-editor-domains.md). | .19 inventory |

## Tasks

- [ ] T001 Verify the published .15 tools as the baseline; PR #42 integration and clean build; A1
- [ ] T002 Revise shared artwork across two themed uses; T001; A2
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
| A1 | Q-06 | Download all .15 assets, verify hashes and revision, compare installed CLI and MCP output | 0 | NOT_RUN |
| A2 | R-14, Q-04 | Change a shared default. Verify consumers, unaffected override, stale refusal and cold equality | 0 | NOT_RUN |
| A3 | R-03, R-04 | Catch narrow-width overflow and contrast regression, show repair and distinguish missing evidence | 0 | NOT_RUN |
| A4 | R-09, R-12 | Verify exact ticks, pivots, linked and independent cels, unchanged pixels outside a selection | 0 | NOT_RUN |
| A5 | R-05, R-13 | Decode packaged targets independently, verify repeatable archive, refuse altered inventory | 0 | NOT_RUN |
| A6 | R-11, Q-02 | Compare two independent producers with neither installed. Reject changed media and mismatched evidence | 0 | NOT_RUN |

## State

**Step**: approach
**Waiting on**: .15 release qualification and T002 design review
**Next**: Verify the .15 release before implementing T002 on 048-artwork-production.

### Outcome checkpoint
**Outcome**: Owner direction above. Public preview, one editable source through review and verified production.
**Milestone**: A1. Installed public .15 tools reproduce the same decoded review.
**Critical path**: Merged [#42](https://github.com/pevyhlas/agentgraphicdesign/pull/42), release verification, then T002 through T006.
**Allocation**: One sequential delivery at a time from 2027-01-01. No additional spending or deadline authorized.
**Progress**: [Candidate evidence](https://github.com/pevyhlas/agentgraphicdesign/pull/42). No programme child integrated.
**No-progress changes**: 0
**Progress limit**: 3
**Selection**: T001 establishes the release baseline. Defer consumer and worker changes.
<!-- Verdicts live in publisher-authored PR reviews, never in this record (workflows/review.md). -->
