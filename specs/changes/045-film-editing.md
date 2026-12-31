# Change: Edit motion, mix cues and master short films through experimental.13

**Opened**: 2026-12-31

**Parts**: P1, P1.1, P1.2, P4

**Journeys**: J-01, J-02, J-03

**Tags**:

**Tier**: T3

**Parent**: none

<!-- For a decision delivery carrier only: **Implements**: specs/changes/<change-id>.md#Tasks T003 -->

## Intent

Owner, 31 December 2026: “please proceed with 11-13”. Let projects direct
motion, mix effects, reuse work and deliver an accessible short trailer.

## Spec edits

| Level | ID | Edit | Note |
|-------|----|------|------|
| L1 | film | additive film v1 fields, mix, transitions, indexed reuse and timed captions | external codecs remain project-owned |
| L2 | P1.2.B-02, P4.B-02 | compile motion, direct shared review and production | no new service |

## Bounds

- C-01, C-03, C-07: existing .NET and Skia only. External H.264 and AAC
  encode for a private trial, no encoder, worker or script in the product.
- C-06, C-08, C-09: optional film v1 inputs, no changes to native formats,
  no selection database. Previous outputs disposable; cold build oracle.
- Q-01 to Q-04: integer timing and explicit mix; bounded input, output,
  prior reads, decode, drawing and plan expansion; staged publication.
- Others in scope: hold.

<!-- For delegated delivery, see Delivery paths, Stays owner and Escalate if in workflows/review.md#approval-and-delegated-delivery. -->

## Approach

Base dcabda7. Extend the separate film contract. Avoid another dispatch
surface and a persistent edit cache. Compare frame-level reuse to a cold
master after camera, graphic and sound edits. For distribution, deliver a
numbered master, audio and timed text, then encode independently outside AGD.
No imported project logic. Creative approval stays with the project.

## Tasks

- [ ] T001 .11 eased keys and wipe transitions; design; frame controls
- [ ] T002 .12 templates, mix and incremental PNG rendering; T001; cold oracle
- [ ] T003 .13 animated artwork and caption export; T002; delivery checks
- [ ] T004 installed multi-encounter trailer; T003; decode, timing and parity

## Checks

Independent architecture/input and implementation review covering code, tests,
file safety, licensing, CLI/MCP and packaging. Required CI and advisory comparison.

## Acceptance

<!-- Result: NOT_RUN, PASS, FAIL, BLOCKED or NOT_APPLICABLE; evidence in Check or below. -->

| Item | Proves | Check | Attempts | Result |
|------|--------|-------|----------|--------|
| A1 | P1.2.B-02 | exact motion keys and easing, template binding, wipes and range equivalence | 0 | NOT_RUN |
| A2 | Q-01, Q-02 | overlapping PCM with gain and envelopes, no clipping or silent truncation, timed text and animated frames | 0 | NOT_RUN |
| A3 | Q-03, Q-04 | pinned reuse vs cold, malformed and stale inputs, cancellation, confinement and no partial writes | 0 | NOT_RUN |
| A4 | P4.B-02 | installed CLI/MCP parity, Skill, prior film and bundle checks | 0 | NOT_RUN |
| A5 | R-03 | at least two gameplay encounters, animated 3D artwork, independently decoded master and external MP4, cold vs edit cost | 0 | NOT_RUN |

## State

**Step**: design
**Waiting on**: independent review
**Next**: T001 supplies the resolved geometry needed for reuse.
045-film-editing, no PR. Standing branch and PR authority. Integration only
with independent review, required checks and owner authorization. No holds,
release, deployment, attempts or fixes.
<!-- Keep remaining obligations here. Link evidence; don't transcribe the PR timeline. -->
<!-- Set Step to specified for a spec-only PR that leaves delivery tasks open (workflows/change.md). -->
<!-- For a T3 spec record newly delegating delivery: **Feature status**: pending -->
<!-- Outcome checkpoint format: .prdkit/scripts/bash/outcome-checkpoint.md -->
<!-- Verdicts live in publisher-authored PR reviews, never in this record (workflows/review.md). -->
