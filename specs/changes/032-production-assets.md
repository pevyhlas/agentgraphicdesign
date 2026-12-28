# Change: Production asset batches and reusable graphics

**Opened**: 2026-12-28

**Parts**: P1, P4

**Journeys**: J-01, J-02, J-03, J-04

**Tier**: T2

**Parent**: none

## Intent

Let maintainers build a full manifest, resize raster exports consistently across tools,
and reuse and review graphics through generic, project-independent operations.

## Spec edits

| Level | ID | Edit | Note |
|-------|----|------|------|
| L2 | P1.B-21, P1.B-22, P1.I-09 | Clarify publication inventory accounting | Preserve scan and alias rules |
| L2 | P4 | Align file export sizing | Keep inline previews separately bounded |
| L2 | P1 | Document optional C# authoring and diagnostic APIs | No new document schema |

## Bounds

- C-01, C-03, C-04: use the existing .NET engine and Skia dependency across surfaces.
- C-06, C-09: retain versioned project files and the existing manifest contract.
- C-07, C-08, N-05: keep the independent producer example generic and exchange files only.
- C-11: leave existing capability gates and qualification claims unchanged.
- Q-01, Q-02: check deterministic output and report unsupported or lossy inputs.
- Q-03, Q-04, Q-05: retain per-file publication, resource budgets and platform gates.
- Others in scope: hold.

## Approach

At fcb7c80, publication discarded every ancestor inventory on each write. Retain the
fresh comparison phase and account for AGD's own directory changes under the quiescent
filesystem assumption. Share raster sizing in Core. Keep reusable asset operations
independent of consumer code, artwork and schemas.

## Tasks

No remaining implementation tasks.

## Checks

Check L2 promises against the shared engine and file boundaries. Exercise missing, stale
and unchanged outputs, alias refusals, scale rounding, dimension caps and image detail.
Require code, architecture, security and test review. Operations review is inapplicable
unless packaging, CI or platform support changes.

## Acceptance

| Item | Proves | Check | Attempts | Result |
|------|--------|-------|----------|--------|
| A1 | P1.B-21, P1.B-22, P1.I-09 | AssetNormalizationTests, AssetPathPolicyTests, AssetPipelineTests | 2 | PASS |
| A2 | R-01, Q-02, Q-03 | ExportViewportTests, DocumentToolsTests export and preview cases, VectorAssetProducerTests, SkiaRendererTests | 2 | PASS |
| A3 | R-01, Q-02 | ProductionAuthoringTests for nine-slice, component and linked image operations | 1 | PASS |
| A4 | R-01, Q-01 | RenderedTextContrastTests and ColorVariantTests | 1 | PASS |
| A5 | Q-02, Q-03 | NineSliceSeamTests detect discontinuities and accept matching edges | 1 | PASS |
| A6 | R-07, Q-01 | Producer-neutral example emits a deterministic PNG and descriptor; verify on a supported profile | 1 | PASS |

## State

**Step**: verification
**Waiting on**: PR checks
**Next**: Verify the PR head on Linux x64 and record the scoped reviews.

The standalone .NET producer reproduced the same 32×32 tile twice. The fcb7c80
CLI verified decoded RGBA on macOS arm64 and imported it on Linux x64 (.NET 10
Noble under Docker), with identical metadata digest and decoded RGBA hash.
The macOS import gate refused as designed. No admission or provenance claim.

Local working tree based on fcb7c80, .NET 10.0.113 macOS arm64, Release:
406 focused tests passed. Evidence: `.prdkit/cache/evidence/032-production-assets/isolated.log`
and `build.log` in the same directory. The first run exposed an obsolete generic error
assertion and a shared temporary parent above the directory cap. Updated the assertion
and used a short isolated temporary path to fit Unix socket limits. This is local evidence;
final integration and qualified-platform checks remain pending.

Record created from the template on the assigned feature branch because the numbering
helper refused an unrelated worktree with legacy history paths.
