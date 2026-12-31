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


## Checks

Independent architecture/input and implementation review covering code, tests,
file safety, licensing, CLI/MCP and packaging. Required CI and advisory comparison.

## Acceptance

<!-- Result: NOT_RUN, PASS, FAIL, BLOCKED or NOT_APPLICABLE; evidence in Check or below. -->

| Item | Proves | Check | Attempts | Result |
|------|--------|-------|----------|--------|
| A1 | P1.2.B-02 | FilmTests exact keys, easing, templates, wipes and installed slice equality | 1 | PASS |
| A2 | Q-01, Q-02 | FilmTests overlap, gain, envelopes, clip and overrun refusal, WebVTT and animation; independent sample oracle | 1 | PASS |
| A3 | Q-03, Q-04 | FilmTests pinned reuse vs cold, malformed and stale inputs, cancellation, confinement and no partial writes | 1 | PASS |
| A4 | P4.B-02 | installed CLI/MCP parity, Skill, prior film and bundle checks | 1 | PASS |
| A5 | R-03 | two encounters, 36 verified artwork frames, 450 decoded frames and 720,000 exact PCM samples; edit reused 433 frames and matched cold | 1 | PASS |

## State

**Step**: review
**Waiting on**: independent final review and required CI
**Next**: Open 045-film-editing PR and close before final review.
Design review at 897eaf9; recorded WebVTT reference. The portability check
required a new digest after updating only the package version assertion.
No platform branch change. No hold, release, rollout or consumer upgrade.
Linux x64 at f3e87f2: 3,864 source and 120 installed passes. Editing the
title, audio and captions took 47.355 seconds against 187.015 cold. One
workstation trial. The prior 25-frame master section also matched exactly.
<!-- Keep remaining obligations here. Link evidence; don't transcribe the PR timeline. -->
<!-- Set Step to specified for a spec-only PR that leaves delivery tasks open (workflows/change.md). -->
<!-- For a T3 spec record newly delegating delivery: **Feature status**: pending -->
<!-- Outcome checkpoint format: .prdkit/scripts/bash/outcome-checkpoint.md -->
<!-- Verdicts live in publisher-authored PR reviews, never in this record (workflows/review.md). -->
