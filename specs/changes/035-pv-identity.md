# Change: Use PV for the public .NET namespace, packages and project attribution

**Opened**: 2026-12-30

**Parts**: P1, P4

**Journeys**: J-05

**Tags**: packaging

**Tier**: T2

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
macOS baseline after mapping its publisher prefix only. Keep CI permissions unchanged.

## Tasks

## Checks

Verify project paths, locked restore, platform fixtures, dependency and notice checks,
Release tests, installed tools and package metadata.

## Acceptance

| Item | Proves | Check | Attempts | Result |
|------|--------|-------|----------|--------|
| A1 | R-01 | Build and test both surfaces with the renamed engine | 0 | NOT_RUN |
| A2 | Q-06 | Clean package smoke and PV identity inspection | 0 | NOT_RUN |

## State

**Step**: verification
**Waiting on**: clean package smoke, CI and independent review
**Next**: Record results for 035-pv-identity on the PR before integration.
