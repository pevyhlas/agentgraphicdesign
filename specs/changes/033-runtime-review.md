# Change: Review runtime screenshots, component and font consistency, and track asset provenance across platforms

**Opened**: 2026-12-30

**Parts**: P1, P4

**Journeys**: J-02, J-03, J-05

**Tags**:

**Tier**: T2

**Parent**: none

## Intent

Agents need to compare rendered components with runtime captures and trace their
assets to installed outputs. Maintainer requested this work and a release on
2026-12-30. Target an experimental 0.4.0 preview.

## Spec edits

| Level | ID | Edit | Note |
|-------|----|------|------|
| L2 | P1 | Runtime evidence and asset inventory | Authoring and pipeline |
| L2 | P4 | Expose inventory with asset checks | Existing CLI |

## Bounds

- C-01, C-03, C-07, C-08: generic C# helpers with synthetic tests and no new dependencies.
- C-06, C-09: read-only analysis, unchanged authoring and manifest formats.
- C-10, C-11: no machine paths in reports, no expansion of filesystem admission.
- Q-03: bound total regions, decoded pixels and aggregate extraction; preserve import and linked image caps.
- Others in scope: hold.

## Approach

Add bounded in-memory Core authoring checks for decoded screenshot regions against
reference pixels and layout metrics (component size, inset, gap, border, icon size);
compare explicit runtime and design font identities, reporting unknown and fallback.
Use the existing PNG verifier with a separate bounded 4K review budget. Extend manifest
processing to emit ordered source and generated output identities for downstream runtime
matching against independently observed bytes. Report missing and divergent installed
outputs; matching bytes do not prove origin. Extract sheet cells and check alpha borders.
Use shared guard policy and no new MCP file access. Check portable fixtures across
hosts without granting platform support. Keep format 1 intact.

## Tasks

No implementation tasks remaining. Track the release check in A3.

## Checks

Compare good and damaged regions, explicit fonts, missing and divergent runtime
assets, portable fixtures and installed package behaviour.

## Acceptance

<!-- Result: NOT_RUN, PASS, FAIL, BLOCKED or NOT_APPLICABLE; evidence in Check or below. -->

| Item | Proves | Check | Attempts | Result |
|------|--------|-------|----------|--------|
| A1 | Q-02 | RuntimeReviewTests | 2 | PASS |
| A2 | Q-01, Q-02 | AssetsCommandTests: missing, different and matching installed bytes | 2 | PASS |
| A3 | Q-06 | Tracked-source bundle, CLI and MCP shim smoke with runtime comparison | 2 | PASS |
| A4 | Q-03 | RuntimeCapture_ReviewsUhdWithoutRelaxingImport and sheet budget tests | 2 | PASS |

Linux x64, SDK 10.0.113: locked restore, Release tests (3674 passed),
format verification, public repository check and doctor (advisories). The first
run caught package identity drift and a nullable test assertion. Host support
unchanged. Review added runtime refusals and isolated budget cases. Portability
lint, platform rules and fixtures passed. A real transparent renderer sheet
exposed ancillary metadata outside the import profile. After limiting those
chunks to capture review, 237 PNG and review tests passed. Three extracted
cells were nonempty and had no two-pixel border violations. Rebuild and record
the exact publication revision and hashes separately.

## State

**Step**: verification
**Waiting on**: GitHub write access and independent published reviews
**Next**: submit for CI and host review when publication access is available.
<!-- Outcome checkpoint format: .prdkit/scripts/bash/outcome-checkpoint.md -->
<!-- Verdicts live in publisher-authored PR reviews, never in this record (workflows/review.md). -->
