# Change: Design an editable semantic source for repeatable agent iteration and skill-guided authoring over the AGD engine

**Opened**: 2026-12-30

**Parts**: P1, P1.1, P1.2, P4

**Journeys**: J-01, J-02, J-03, J-05

**Tags**: authoring, references, skills, mcp

**Tier**: T3

**Parent**: none

## Intent

An agent should be able to revise one element in a repeated layout without
rewriting its siblings or hand-maintaining engine identifiers. The first proof
is a second edit after a fresh start, followed by review and export.

Owner, 2026-12-30, conversation:

> I think we should have semantic language defined in agentggraihcdesign that would be then compiled/translated to the engine and it would be super simple for agents to use and more importantly iterate on it.
>
> & we should have a way how to evaluate for theme consistency as well
>
> & please see blood language https://blood-lang.org/ -- and see how we should adopt similar principles for agd for this

Shared direction: “we should switch to mcp 2.0 and heavily focus on skills where makes sense”
and “we don't want to use agent inteligence where not needed and steps are determined”.
Reference example: “name.subname.AndSoOn”. Preserve the option to replace the external producer.

## Spec edits

| Level | ID | Edit | Note |
|-------|----|------|------|
| L0 | J-01, J-02, R-14 | second-edit and theme outcomes | Experimental |
| L1 | D-03, D-08, D-09, D-12 | keep flat tokens, Git ownership, external stills and the native engine | Semantic source authoritative |
| L1 | D-18, D-29 | revisit SDK and packaged discovery | Preserve guide authority and no consumer skill files |
| L2 | P1.1, P1.2, P1, P4 | language, compiler, engine and thin clients | No independent runtime |

## Bounds

- C-01, C-03, C-04: .NET Core owns compilation; new dependencies require D-01 approval.
- C-06, C-09, Q-01, Q-04: one versioned source; deterministic expansion; preserve native
  field meanings; reject stale inputs before atomic replacement.
- C-07, C-08: supplied local artwork only. No producer invocation or consumer code.
- Q-02, Q-03, P4.I-01: bounded, confined checks report gaps and unsupported evidence.
- C-11, Q-05, Q-06: no new qualification; test clean installed packages before delivery.
- Others in scope: hold.

## Approach

[Design and worked requests](../architecture/semantic-authoring.md). Baseline
`17d63a1`, Linux x64 installed preview: three cards through lint took five calls
and 3,640 argument bytes. Precomputing positions and omitting IDs and orders took
three calls and 2,530 bytes with identical PNG output. `title-2` failed as a node
ID; `fontSzie: 36` survived strict validation with effective size 16.

Choose a compact typed source compiled to ordinary engine nodes. A transient
builder loses reusable intent on reopen. Two editable copies risk divergence.
A general scripting language introduces execution and dependency costs.

Separate delivery changes after approval: full compile and safe edits, measured
theme checks, then dependency-based reuse if beneficial. Independently qualify
SDK v2 before serving skills. Reconcile 009 phase A and its prerequisites before
changing discovery. Preserve 013's family scope and 014's admission boundary.

## Tasks

- [x] T001 Confirm source ownership and the language boundary with owner and independent design reviewer.
- [x] T002 Bind compiler, theme and failure guarantees to part specifications and delivery checks.
- [x] T003 Reconcile D-18 and D-29 with optional packaged skills and SDK v2 defaults.
- [x] (P1.1) T004 Typed tree, replaceable JSON syntax and targeted source editing; round trip and refusal tests.
- [x] (P1.2) T005 Expansion, layout, themes, asset checks and dependency evaluation; compare clean builds.
- [x] (P4) T006 Expose shared operations on CLI and MCP with packaged guidance and smoke tests.

## Checks

Require bounds, doctor and a clean diff. Design review cannot qualify future code.
Subsequent delivery proofs:

- Fresh CLI and MCP: inspect, then one guarded named edit with preview. Reopen
  after exit. Compare with a clean compile; check sibling identity, reflow,
  stable output and source diff. Repeat after reordering and localization.
- Reject stale inputs, unknown keys, duplicate slots, cycles, mistyped units,
  excess expansion and write failure without changing the prior source.
- Compare two themes at two widths with a long title. Include wrong role with the
  same RGB, spacing drift, font fallback, unreadable contrast, expired exception,
  incomplete evidence and a clean control. Show changed coverage and replay case.
- Substitute an independently produced PNG for the same key. Verify no producer
  runtime dependency. A content change requires an explicit new pin.
- SDK 2.5.0 candidate: verify full lock graph, notices, audit, stdio size and raw
  duplicate-property handling, SDK defaults, skill integrity and fallback.
  Measure cold discovery, request bytes, calls, retries and correct edits separately.

## Acceptance

| Item | Proves | Check | Attempts | Result |
|------|--------|-------|----------|--------|
| A1 | R-04, Q-04 | Independent design review and owner decision: authoritative source and detached export | 1 | PASS |
| A2 | R-02, R-03, Q-02 | Linux Skia tests: role, contrast, glyph, reflow, dependency invalidation and write refusal | 2 | PASS |
| A3 | R-01, P4.B-04, P4.B-07 | SDK discovery, skill digests, CLI and MCP reopen tests | 2 | PASS |
| A4 | R-14, Q-06 | Linux SDK 10.0.113 at 36f6e7e: 3,707 tests, 110 installed checks, matched receiver pixels and independent substitution | 1 | PASS |
| A5 | R-14, Q-02 | Installed 0d13238: day and night at 800 and 960 passed 44/44 slots. White titles on white cards failed only the two day cases. | 1 | PASS |

## State

**Step**: verification
**Waiting on**: publication access and hosted CI
**Next**: attach the exact-source package and cross-tool verification results to the PR and recheck the integration base.

Owner, conversation 2026-12-30, scope and target (1.0.0-experimental.1; no GA promotion):

> & I approve all PRs that cover this plan until we get to next experimental version - lets make it 1.0.x - you can merge as you go

Local branch `036-semantic-authoring` on 035. Independent design review passed.
Implementation feedback led to outline and weight measurement, explicit state
and case evidence, targeted property replacement, CLI error handling and MCP
gate corrections. Follow-up code, test and dependency reviews passed after
isolating the requested matrix from invalid baseline geometry. The migration
inventory accounts for discovery assertions only. Measurement reuse is operation-local. Keep full compilation
as the reference while evaluating further reuse against project workloads.
