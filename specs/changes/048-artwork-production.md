# Change: Coordinate reusable artwork through verified production handoff after experimental.15

**Opened**: 2027-01-01

**Parts**: P1, P1.1, P1.2, P4

**Journeys**: J-01, J-02, J-03, J-04, J-05, J-06, J-08

**Tags**: artwork, production

**Tier**: T3

**Parent**: none

## Intent

An agent should be able to revise a shared illustration once, review the affected layouts,
animate it, package its variants and trace selected renders to the files the project approved.
Owner, 2027-01-01, art tools conversation:

> lets do release and then proceed with .16 and .17. and .18 and .19
> and .20
> approved, please continue - also follow the same rules, consider all in plan approved and you can merge once green.

Design, deliver and review each milestone separately. [#42](https://github.com/pevyhlas/agentgraphicdesign/pull/42#pullrequestreview-6583507022) resolved IN-ba48a8633a14 r1.

> I grant approval for next 24h for the discussed work, merge them once green

[#43](https://github.com/pevyhlas/agentgraphicdesign/pull/43#pullrequestreview-6583782929) resolved IN-025309b3c585 r1. After #45 re-review:

> I have already granted overall approval for mentioned work until .20 release, please merge once green

Merge authority extends through .20. Keep all GitHub checks and reviews.

> yeah, lets do consolidate. approved 45, why does it block on my approval all the time? I granted you to proceed. Lets do consolidation and please proceed

Publish .16–.20 together as experimental.20 after A5, A6 and release verification.

IN-4e627e3c2034 r1 for #44 only:

> Extend one round (Recommended)

One additional correction and verification round for A3, including independent review.
Retain measured local role changes and leave contrast unpaired under missing state.

IN-836cd9e46790 r1, owner, 2027-01-02, artwork roadmap conversation, #47 only:

> Extend one round (Recommended)

Allow one additional correction and verification attempt for 052 A2/A3, covering
sheet input limits and structured errors, installed tests and independent review.
Keep all review and merge gates. This permits implementation correction 3 of 3.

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

## Approach

Carry one edited example from cross-file reuse into the gallery and delivery trials.
Keep syntax, compiler and engine distinct. Leave [film](../architecture/film.md) unchanged.
T002 (`82eadeb`): extend the [map](../architecture/semantic-authoring.md#replaceable-artwork-producers)
for authored, test and project cases. Keep broad and exact selectors. Inspect, preview
and edit one existing pin. Add entries directly in the file.

| Candidate | Outcome and existing work | Dependency |
|-----------|---------------------------|------------|
| .16 | Shared artwork library, theme variants and guarded edits. Trace exact uses across two sources, including an override. | Public .15 verified |
| .17 | [Paired layout review](https://github.com/pevyhlas/agentgraphicdesign/pull/44) | .16 edit trial |
| .18 | [Shared illustrations, regional raster edits and exact exposure review](https://github.com/pevyhlas/agentgraphicdesign/pull/45) | .17 review trial |
| .19 | Optical masters, platform targets and deterministic kits. Reconcile [013](013-brand-workflow-uptake.md) S06–S09 and D-22 through D-25, including their prerequisites, before opening those deliveries. | .18 assets and required review, geometry and platform work |
| .20 | Compose verified 2D and external 3D outputs using the same asset slots. Trace descriptor and media digests to project-approved pins. Coordinate [014](014-full-editor-domains.md). | .19 inventory |

## Tasks

- [ ] T005 Produce and verify a family of platform assets; T004 and 013 prerequisites; A5
- [ ] T006 Substitute an external producer and verify the handoff; T005; A6

## Checks

Use fresh installations, one agent-facing example per milestone, CLI and MCP parity and
deliberately invalid inputs. Verify every publication independently.
For A2, test both directions of substitution, prefix collisions, wrong media, duplicate
members, unknown targets, unsafe paths and stale writers. Check guide and Skill against
installed experimental.16. Verify cold parity after editing each branch independently.

## Acceptance

| Item | Proves | Check | Attempts | Result |
|------|--------|-------|----------|--------|
| A1 | Q-06 | [Four downloads, revision, CLI/MCP and receiver](https://github.com/pevyhlas/agentgraphicdesign/pull/42#issuecomment-8282052696) | 1 | PASS |
| A2 | R-14, Q-04 | [Installed CLI and MCP](https://github.com/pevyhlas/agentgraphicdesign/pull/43): exact impact, stale refusal, cold equality | 2 | PASS |
| A3 | R-03, R-04 | [Gallery](https://github.com/pevyhlas/agentgraphicdesign/pull/44): narrow overflow, contrast, repair, missing evidence and local roles | 4 | PASS |
| A4 | R-09, R-12 | [Installed CLI and MCP](https://github.com/pevyhlas/agentgraphicdesign/pull/45): exact ticks, pivots, linked and independent cels, unchanged outside pixels and structured limit refusal | 3 | PASS |
| A5 | R-05, R-13 | Decode packaged targets independently, verify repeatable archive, refuse altered inventory | 0 | NOT_RUN |
| A6 | R-11, Q-02 | Compare two independent producers with neither installed. Reject changed media and mismatched evidence | 0 | NOT_RUN |

## State

**Step**: build
**Waiting on**: nothing
**Next**: Verify and integrate [012 PR-4](https://github.com/pevyhlas/agentgraphicdesign/pull/47), then the analysis increments.

### Outcome checkpoint
**Outcome**: Owner direction above. Public preview, one editable source through review and verified production.
**Milestone**: A5. Verify packaged platform assets against a family of optical masters.
**Critical path**: Satisfy 013 prerequisites for S06–S09, then T005 and T006 in order, then one release.
**Allocation**: One sequential delivery at a time from 2027-01-01. No additional spending or deadline authorized.
**Progress**: .15 public. .16 edits, .17 gallery and .18 motion integrated. [#47](https://github.com/pevyhlas/agentgraphicdesign/pull/47#issuecomment-8306888370) reproduced all 152 placements from #46 with installed tools and checked tokenized crops. Integration pending.
**No-progress changes**: 0
**Progress limit**: 3
**Selection**: Integrate the sheet controls, then measure contrast, coverage and safe zones for A5 before target export. Keep consumer and worker changes separate.
<!-- Verdicts live in publisher-authored PR reviews, never in this record (workflows/review.md). -->
