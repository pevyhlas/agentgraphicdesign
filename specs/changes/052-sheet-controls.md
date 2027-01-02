# Change: Compare vector documents and isolated nodes through CLI and MCP contact sheets

**Opened**: 2027-01-02

**Parts**: P1, P4

**Journeys**: J-01, J-02

**Tags**: artwork, review

**Tier**: T3

**Parent**: 012-review-analysis

## Intent

An agent or reviewer needs to compare marks at their delivery sizes, including one
node from a larger document, without hand-cropping or resampling the exports.
Expose [#46](https://github.com/pevyhlas/agentgraphicdesign/pull/46) through the
existing sheet command and tool. This is 012 PR-4 on the path to 048 A5.
IN-7b6c1b35b9c5 r1 stays queued for a separate review after publication.

## Spec edits

| Level | ID | Edit | Note |
|-------|----|------|------|
| L2 | P1.B-15, P1.B-16 | Reuse crop and font policy for sheets | With implementation |
| L2 | P4.B-01 through P4.B-03, P4.B-07, P4.I-01 | Declare the MCP cutover and controls | Update callers and discovery together |

## Bounds

- C-03, C-04: .NET Core service, Skia rendering, thin adapters. No dependency change.
- C-06, C-10, Q-04: inspect inputs, confine MCP first, avoid host paths in new output.
  CLI stages a sibling PNG and replaces only after checks; refuse overlap with inputs.
- Q-01, Q-02: compare frozen grids and direct raster samples on Linux x64. Report diagnostics.
- Q-03: bound reads, work, labels and output. Dispose on success, failure and cancellation.
- C-09: declare removal of `paths` without an alias. No document format change.
- C-08, C-11, Q-05: synthetic vectors, unchanged D-28 gate. Document D-26's residual risk
  for uninspected reads off admitted profiles. No platform or release claim.
- Others in scope: hold.

## Approach

Baseline `a8c3e30`. **New wording** under [IN-fd48d02323fc r1](013-brand-workflow-uptake.md#missing-acceptance-text-for-s04-and-s05).
These checks restate T009 and T010 from 012 A1 (AC-01–09, 23, 25) and the sheet
portion of A4 (AC-21). Individual historical wording is unavailable.

T009, [D-26 references](../decisions/D-26.md#references-and-boundaries) and
[matrix](../decisions/D-26.md#contact-sheet-matrix): CLI accepts a path with optional
last `#` and canonical GUID. MCP requires `refs` of closed `{document,nodeId?,label?}`
objects. Reject `paths` even alongside `refs`. CLI `--label` binds in occurrence
order, one per reference when supplied, including repeats. Reject mismatched counts.
`--labels` controls display independently of these captions and condition labels.
Keep SDK defaults. Both expose gap,
sheet colour, labels and font policy. No conditions retains the existing grid.

Use repeated CLI `--condition` JSON objects or MCP `conditions` with required `size`
(`native`, `fit` or integer edge) and optional `background`, `zoom`, `label`.
Alternatively expand `--sizes`, `--backgrounds`, `--zoom` (MCP arrays and integer)
in size-major order, defaulting omitted axes to fit, source ground and 1. CLI lists
split on commas outside CSS functions; `null` selects source. Reject empty lists,
mixed forms, matrix columns and transpose without conditions. Bound each axis and
check the product against 32 conditions and 256 cells before expanding any pairs,
opening files or rendering. Keep cell 128 for fit,
gap 8, sheet `#f4f4f5`, labels off and system fonts on by default.

Use the shared reference reader and one inspected session, including non-strict
measurement and legacy labels. Matrix captions use only bundled Inter. Measure
D-10 node viewports on read-only isolated probes with tokens, retaining just bounds
and diagnostics. Plan before drawing. Group equal source and crop visits, even when
separated by other references, keeping at most one snapshot live and preserving map
and diagnostic order. CLI must work without constructing a document store, including
inside read-only projects. MCP confines paths and reads without store lookups. Matrix results
include normalized conditions, reference indices, relative POSIX paths (null outside
the base), exact byte digests, node IDs, placement, raster dimensions, zoom, bounded
diagnostics and PNG metadata. Preserve legacy whole-document output goldens.

T010, [D-27](../decisions/D-27.md#verification-layers-every-slice-cites-this):
exercise the shared operation through both installed tools, including real stdio.
Update manifest, parity table, capabilities, changelog, guide and examples. Keep
semantic `design matrix`, analysis, gallery and later platform work separate.

## Tasks

- [ ] T009 Expose inspected vector sheets with node crops and condition controls; 012 PR-3; A1–A3
- [ ] T010 Prove parity, limits, discovery, failure safety and installed results; T009; A1–A4

## Checks

Compare the pinned .18 vector pair across CLI, MCP and #46 controls, both orientations,
opaque and checker grounds and exact magnification. Include tokenized non-square crops.
Vary each caption independently on light and dark sheets; require pixel changes only
in its band half. Directory Inter Bold at weight 400 must change the text tile while
both matrix captions remain identical.
Compare two differently labelled occurrences of the same input on installed CLI and
MCP. Verify both captions in the map and PNG without renaming the document.

Check at and over 64 matrix and 256 grid references, 32 conditions, 256 cells,
2048 inline pixels per side before rasterization, 16 MiB per file, 64 MiB total
including fonts and 256 directory entries. Preserve the 257-reference refusal.
Count opens, copies, loads, renders and disposal. Test missing and strict fonts,
ordered skip and bounds notes, duplicates, malformed inputs, native assets, escapes,
links and special files on admitted profiles. Refuse an oversized shorthand product
on both surfaces with `RESOURCE_LIMIT`, no pairs constructed and no reads or renders.
Run installed CLI from a read-only input tree with a writable destination. Compare
directory entries and bytes: only the requested PNG changes on success, no store,
staging residue or other changes on refusal or cancellation. Verify CLI JSON and exits, MCP schema, image and
matching structured and text results, errors and discovery from a clean archive.

## Acceptance

| Item | Proves | Check | Attempts | Result |
|------|--------|-------|----------|--------|
| A1 | J-02, Q-01, Q-02 | Frozen grids, decoded matrix pixels, maps, isolated nodes and labels | 1 | PASS |
| A2 | Q-03, P1.B-16 | One capture and font load, bounded visits, sizing, diagnostics and disposal | 1 | PASS |
| A3 | Q-04, P4.I-01 | Confined references, structured refusal and unchanged files | 2 | PASS |
| A4 | P4.B-01, P4.B-02, P4.B-07 | Installed parity, object schemas, discovery and cutover | 2 | PASS |

[Linux x64 verification](https://github.com/pevyhlas/agentgraphicdesign/pull/47#issuecomment-8306888370)
on `df0d2fd`: four grid and four matrix PNGs reproduced, all 152 placements matched.

## State

**Step**: review
**Waiting on**: closing revision verification, fresh review and GitHub gates
**Next**: Close structurally and verify `052-sheet-controls` on
[#47](https://github.com/pevyhlas/agentgraphicdesign/pull/47).
Standing authority through .20 per 048. No holds. Design correction 1 of 3 after
three medium findings on `1930943`. Initial stdio fixture read the image as text;
corrected the fixture to read structured data. `efd8f35` failed the portability
inventory after the one-line caller cutover. No guard or return changed. A signal
probe left files intact but terminated the CLI directly. Cooperative exit 130 and
the reviewed inventory passed locally. A wire probe on `91bc0b0` accepted quoted
zoom. `df0d2fd` enforced integers, preserved nullable defaults and omitted
destination details from unsafe-path messages. Installed checks passed. Code, security,
architecture, tests and spec-fit apply. No release, CI, packaging or platform change.
<!-- Verdicts live in publisher-authored PR reviews, never in this record (workflows/review.md). -->
