# Change: Use PV for the public .NET namespace, packages and project attribution

**Opened**: 2026-12-30

**Parts**: P1, P4

**Journeys**: J-05

**Tags**: packaging

**Tier**: T3

**Parent**: none

## Intent

Use the maintainer's requested PV identity across the public sources and both tools.
Existing projects keep their document formats and command names.

## Spec edits

| Level | ID | Edit | Note |
|-------|----|------|------|
| L1 | Interfaces | Update project references | No document or protocol change |
| L2 | P1, P4 | Update source paths | Same engine and adapters |

## Bounds

- C-01: preserve MIT terms, dependency identities and third-party notices.
- C-09: use one namespace and package family; document how to update consumers.
- Q-06: restore the locked graph and test both installed tools from a clean archive.
- Others in scope: hold.

## Approach

Rename the solution, projects, code, tests, configuration and release tooling together.
Preserve assembly entry points and test selection. Verify the original portability
inventory before updating hashes for namespace-only edits. Compare the digest-pinned
macOS baseline after mapping its publisher prefix only. Resolve the stage fixture from
each Git tree independently. Keep CI permissions unchanged. The package and source
cutover is a breaking interface change requiring design and owner review.

## Tasks

## Checks

Verify project paths, locked restore, platform fixtures, dependency and notice checks,
Release tests, installed tools and package metadata.

## Acceptance

| Item | Proves | Check | Attempts | Result |
|------|--------|-------|----------|--------|
| A1 | R-01 | Linux x64 SDK 10.0.113 at f2ff860: 3,681 Release tests passed | 1 | PASS |
| A2 | Q-06 | Same revision: both PV package contracts and 106 installed checks passed | 1 | PASS |
| A3 | Q-05 | Linux SDK 10.0.113: stage self-tests and matching fixture bytes at 7258db7 and f2ff860 | 2 | PASS |

## State

**Step**: verification
**Waiting on**: final verification, CI, independent design review and owner approval
**Next**: Repeat clean package smoke and record the results on the PR for 035-pv-identity.

The initial comparator assumed the current fixture path on both revisions. The
repair checks each committed tree separately and rejects ambiguous directories.
