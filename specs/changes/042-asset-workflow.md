# Change: Trace project assets, stage selected previews and prepare linked images

**Opened**: 2026-12-31
**Parts**: P1, P1.1, P1.2, P4
**Journeys**: J-01, J-02, J-03, J-05
**Tags**: production, setup
**Tier**: T3
**Parent**: none

## Intent

Experimental.6: from a shipped filename, find editable sources and review a selected change in one fresh directory. Agents currently filter the same manifest separately for export and review, search assemblies to check versions, and recode presentation PNGs before linking. Owner requested .6 for both libraries; .7 contextual review precedes future video work.

## Spec edits

| Level | ID | Edit | Note |
|-------|----|------|------|
| L1 | D-08, D-09 | Project workflow and detached linking | Existing manifest and producer contracts stand |
| L2 | P1.2.I-01, P4.B-02 | Bounded workflow requests, discovery and checks | Shared CLI/MCP |

## Bounds

- C-01, C-03, C-04: holds: .NET only, existing producers and Core authoritative for both adapters.
- C-06–09: holds: optional versioned project files, no external code execution, original inputs retained, no change to document or admission formats.
- Q-01–05, C-10–11: holds: existing path confinement, platform and byte/pixel budgets, generated sibling names, fresh staging, honest partial scope.
- Others in scope: hold.

## Approach

Base 088e2b9. Extend the `design` request with Core actions, a discoverable guide and packaged Skill. `setup FILE` reads strict ≤16 KiB JSON {version:1,tool:"agd",package?,revision?,requires?}; report package, Core metadata revision or unknown, capabilities, exact mismatches with nonzero CLI and completed MCP error. No authenticity or installation claim.

`trace` and `stage` read a strict project-owned .workflow.json v1 beside an asset manifest. Bind relative runtime names to declared output paths, optional named groups of runtime paths, optional recipe labels and optional baseline directory. Select by exact case-sensitive runtime path, group or source, or all mapped rows. Show known shared source dependents and reason, missing/external steps explicitly; reject ambiguous mappings and unknown selectors. Keep selections bounded (512 entries, 256 KiB workflow, 1 MiB manifest, bounded diagnostics and report). No application scripts, automatic edits or inferred wiring. Trace is read-only. Stage only resolved selections, using existing manifest parsing, validation, engine and vector producer with no writes to the original output tree. Reject custom/system font requests for this preview. Preserve full build/check and orphan semantics separately.

Return the selected inventory, hashes, before/after status and changed pixel counts for comparable PNGs. Publish rendered outputs, labelled contact sheets at bounded sizes and a deterministic index into a fresh directory using the delivery staging path. Missing baseline and non-comparable formats are explicit. Enforce existing pipeline aggregate limits, separate review decode and sheet limits before allocation, a bounded combined output and cancellation; refuse unsafe paths, aliases and links under existing policies including MCP confinement. No broad vector analysis or closure of 012.

`link PNG --expected SHA256 --target KEY -o NEW` accepts a pinned RGBA8 still or composed PNG, checks a bounded, narrow input profile including the presentation encoder's sBIT, preserves exact decoded samples including hidden RGB, verifies a separate strict copy and writes a proposed design.assets.json and provenance in a fresh directory. Leave originals, existing pins, artifact verification and linked-image admission unchanged. Require independent producer verification where applicable. No Blender dependency.

## Tasks

- [ ] T001 Check installed identity and guide the agent; setup controls.
- [ ] T002 Resolve and stage one selection with review evidence; trace and stage tests.
- [ ] T003 Prepare independently pinned linked images; profile and equality tests.
- [ ] T004 Ship the .6 workflow through both adapters and Skill; installed checks.

## Checks

Prove no writes on refusal, cold export parity, selected-only production, shared dependencies, drift and unchanged cases, confinement and resource limits. Compare installed CLI/MCP. Independent design first; architecture, security/license, code, tests and packaging lenses before integration.

## Acceptance

| Item | Proves | Check | Attempts | Result |
|------|--------|-------|----------|--------|
| A1 | R-01, P4.B-02 | Setup match, mismatch and discovery | 0 | NOT_RUN |
| A2 | Q-01, Q-03, R-03 | Selected stage and comparison tests | 0 | NOT_RUN |
| A3 | Q-02, Q-04, P1.2.I-01 | Link sample equality, pin, path and publication controls | 0 | NOT_RUN |
| A4 | R-01, R-14 | Installation, Skill and CLI/MCP examples | 0 | NOT_RUN |

## State

**Step**: design
**Waiting on**: independent design review
**Next**: Check setup and mapping, then exercise detached publication. Branch 042-asset-workflow; constitution permits branch publication and gated integration. No release or rollout. No applicable holds found.
