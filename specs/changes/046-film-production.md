# Change: Deliver experimental.14 cinematic editing, resumable masters, audio, encoding handoff and review

**Opened**: 2027-01-01

**Parts**: P1, P1.1, P1.2, P4

**Journeys**: J-01, J-02, J-03, J-05

**Tags**:

**Tier**: T3

**Parent**: none

<!-- For a decision delivery carrier only: **Implements**: specs/changes/<change-id>.md#Tasks T003 -->

## Intent

An editor needed six manually assembled ranges for 648 HD exposures, custom
graphics and a pre-mix. Bring these steps into the existing agent workflow.
Owner in the art tools conversation, 2027-01-01: “please do all of those in next
release” and “& I grant approval for all”. One experimental.14, including
independent review, private production trials and publication. Preserve workers.

## Spec edits

| Level | ID | Edit | Note |
|-------|----|------|------|
| L1 | [Film production](../architecture/film.md#production-and-delivery) | Extend film production | R-14 unchanged |
| L2 | P1.2.B-02, P4.B-02 | Plan and expose new modes | Same Core, additive film v1 |

## Bounds

- C-01, C-03, C-07, C-08: .NET and existing Skia, no executable dependency, producer code or project materials.
- C-04, C-06, C-09: same typed operation and explicit modes, disposable derivatives.
- Q-01, Q-02, Q-03, Q-04: absolute sampling, bounded deterministic work and guarded fresh publications; separate loss assessment.
- Others in scope: hold.

<!-- For delegated delivery, see Delivery paths, Stays owner and Escalate if in workflows/review.md#approval-and-delegated-delivery. -->

## Approach

Extend the d52206e film compiler and presentation renderer under
[film production](../architecture/film.md). Explicit independent partitions
allow recovery without a scheduler or writeable shared cache. Use an open
frame exchange instead of embedding or invoking a codec tool. Keep private
content, capture and mux outside the release.

## Tasks

- [ ] T001 Recover long masters; existing film plan; A1
- [ ] T002 Render moving titles, effects and source anchors; film plan; A2
- [ ] T003 Edit synchronized audio tracks; existing mixer; A3
- [ ] T004 Profile deliveries and inspect decoded evidence; T001; A4
- [ ] T005 Teach and qualify installed tools; T001 through T004; A5

## Checks

Use independent byte, pixel and sample comparisons, stale and damaged inputs,
cancelled or failed publication, CLI and MCP checks, package and repository gates.

## Acceptance

<!-- Result: NOT_RUN, PASS, FAIL, BLOCKED or NOT_APPLICABLE; evidence in Check or below. -->

| Item | Proves | Check | Attempts | Result |
|------|--------|-------|----------|--------|
| A1 | Q-01, Q-03, Q-04 | Partition, resume, compare assembled bytes and refuse tampering. Enforce per-part and total draw and I/O limits including checkpoint reads and writes, cold and resumed, with structured refusal and no partial master | 0 | NOT_RUN |
| A2 | P1.2.B-02 | Check anchored effects, title pixels, range and invalidation | 0 | NOT_RUN |
| A3 | Q-02 | Check envelope samples, synchronization and clipping | 0 | NOT_RUN |
| A4 | Q-02, Q-03 | Check profiles, decoded damage, readability and pacing reports; refuse excess decoded pixels and bytes with structured limits and no partial output | 0 | NOT_RUN |
| A5 | P4.B-02, R-03 | Installed guide and parity, private long HD trial and encode round trip | 0 | NOT_RUN |

## State

**Step**: design
**Waiting on**: independent design review
**Next**: T001 first to unblock the production trial. Branch 046-film-production;
no PR yet. Design fix 1: make resource refusals explicit obligations.
No runtime attempts or holds. Branch, PR and gated merge under standing
policy; release by owner direction above.
<!-- Keep remaining obligations here. Link evidence; don't transcribe the PR timeline. -->
<!-- Set Step to specified for a spec-only PR that leaves delivery tasks open (workflows/change.md). -->
<!-- For a T3 spec record newly delegating delivery: **Feature status**: pending -->
<!-- Outcome checkpoint format: .prdkit/scripts/bash/outcome-checkpoint.md -->
<!-- Verdicts live in publisher-authored PR reviews, never in this record (workflows/review.md). -->
