# Change: Review capture matrices in context

**Opened**: 2026-12-31 · **Parts**: P1, P1.1, P1.2, P4 · **Journeys**: J-02, J-03 · **Tier**: T3

## Intent

Owner, art tools conversation 2026-12-31: “lets go with .7”. Agents need one
review across a project's captured screens and states. Manual batching can
hide omissions. Whole-screen checks can miss weak foregrounds. This is a
paired PNG workflow, separate from open vector reference work in 012 and
its acceptance criteria. No inbox item is closed.

## Spec edits

| Level | ID | Edit | Note |
|-------|----|------|------|
| L1 | Semantic authoring under D-08 | Project-owned matrix | No capture execution |
| L2 | P1.2.B-02 | Compare contextual evidence | Separate measured and declared facts |
| L2 | P4.B-02 | Matrix verdict and diagnostic output | CLI and MCP |

## Bounds

- C-01, C-03, C-04, C-07, C-08, N-05: Core C# only, no dependency, producer, consumer code, browser or game invocation.
- C-06, C-09, Q-01: strict versioned input, exact case-sensitive keys, ordered results and SHA-256 pins; no release format changes.
- Q-02: label physical pixels, missing data and declared styles. Readability advisories never certify accessibility or block delivery.
- Q-03: 256 KiB manifest, 128 cases, 4 automatic batches of up to 32 pairs and 33,554,432 decode pixels each, 64 MiB total encoded inputs and 64 MiB outputs. Keep at most one pair live. Count analysis and diagnostics. Bound index, HTML and inline response.
- C-10, C-11, Q-04, Q-05: asset inspection and MCP confinement on every read, only generated names and escaped content in a static gallery. Fresh-directory publication. No platform promotion.
- Others in scope: hold.

## Approach

Add `design matrix FILE.matrix.json` with optional `-o NEW` and `guide matrix`.
Expand v1 `subjects` into `subject.size.theme.state` using each subject's
sizes (named width and height), themes and states. Separate `reference` and
`actual` maps bind the keys to file and SHA-256 under optional relative roots.
Reject unexpected keys, unsafe paths, malformed or stale inputs. Treat
omitted entries and absent files as missing evidence, dimension mismatches
as incomparable. Compare all pixels of matching pairs exactly. Never match
by position. Include source labels when known.

Use the existing PNG screenshot decoder and runtime comparator. A subject
may name a region for detailed inspection and up to four grounds for
foreground-mask analysis. Reuse raster measures for both sides with the
delivery analysis budget. Report percentages below 3:1 and new, persistent
or resolved advisories; flag opaque or empty masks as unavailable. Check
optional project rules for gap, typography and color against supplied style
observations; distinguish missing, inconsistent and measured evidence.

Return compact findings and next checks, priority first. Save a hashed index,
paired images, marked difference overlays, native crops, pixelated magnification
and one offline HTML gallery on request, including on completed negative
assessments. Missing evidence and mismatches make CLI exit 1 and MCP signal
failure with the report. Invalid inputs never publish. Existing delivery
gates and image admission remain unchanged. No server, auto-approval or video.
Highlight weak foreground pixels even without drift. Preserve v1 bounds
and evidence semantics in the published contract linked from P1.2.

## Tasks

- [ ] T001 Expand bounded cases and match pinned PNGs deterministically; MatrixTests
- [ ] T002 Measure pixel drift, style evidence and readability after T001; MatrixTests
- [ ] T003 Save one offline gallery with overlays and actionable index after T002; browser and limits
- [ ] T004 Expose installed guide and shared CLI and MCP contract after T003; wire and package checks
- [ ] T005 Compare agent work on the same isolated edits before and after T004; paired workflow trial

## Checks

All review lenses apply. Use synthetic controls and isolated project copies.
The implementing agent will compare installed .6 and .7 on copies of the
same edited source, captures and controls. Record actual agent tool turns
with their counting convention, custom preparation steps, elapsed time,
clean export parity and missing diagnostics. Include preparation on both
sides. Preserve results with PR evidence. No speed threshold. External
agent adoption and live project feedback remain separate observations.

## Acceptance

| Item | Proves | Check | Attempts | Result |
|------|--------|-------|----------|--------|
| A1 | Q-01, R-03 | Matrix expansion, 40 archived pairs, omission and one-pixel controls | 0 | NOT_RUN |
| A2 | Q-02, P1.2.B-02 | Changed crop, masks, style rules, baseline distinction and next checks | 0 | NOT_RUN |
| A3 | Q-03, Q-04 | Gallery in offline browser, limits, unsafe paths and refusal without publication | 0 | NOT_RUN |
| A4 | R-01, P4.B-02 | Installed Skills, CLI and MCP parity and independent producer inputs | 0 | NOT_RUN |
| A5 | R-03, Q-01 | Paired workflow trial: turns, script steps, elapsed time and cold parity | 0 | NOT_RUN |

## State

**Step**: design
**Waiting on**: independent design follow-up after adding the comparative trial (first correction)
**Next**: Implement and verify on 043-context-matrix. Branch publication and gated merge authorized. No holds, release or rollout.
