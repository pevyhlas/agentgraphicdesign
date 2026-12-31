# P1 Core engine — asset pipeline

**Serves**: J-03; R-05, R-13, Q-01, Q-05 · **Code**: `src/PV.AgentGraphicDesign.Core/Assets/` · Part: [P1 Core engine](../p1-core-engine.md)

## What it does

- Reads one asset manifest of exports and SVG sprite sheets, builds the declared outputs and
  checks them read-only for byte and inventory drift.
- Produces outputs through typed in-process producers (D-07), charging each run's budget before
  work; the host owns output copies and I/O.

Detail: the [in-process producer contract](../../../docs/contracts/in-process-producers-v1.md)
and the [asset pipeline guide](../../../docs/asset-pipeline.md).

## Behaviors

Selected previews share the P1.B-21 producer path and occurrence budgets.
The workflow maps exact runtime names to manifest outputs. Trace reports
declared dependencies, including other outputs of shared sources. Stage
retains sprite order, renders selected direct routes in memory and publishes
a detached comparison directory, disjoint from generated and baseline trees.
Full inventory checks remain separate. See `WorkflowTests` and the
[workflow guide](../../../docs/agent-guide.md#trace-and-stage-assets).

- **P1.B-21 Declared outputs only**: build writes only the outputs the manifest declares, each
  published atomically per file; check never writes; outputs no longer declared are reported,
  never pruned. Before publishing, build checks that the union of existing entries and
  planned files and distinct directories below the output root fits the 4096-entry tree
  limit. Replacements and shared parents count once. Check inventories the existing tree
  and can report missing outputs even if building them would exceed the limit.
  Tests: `AssetPipelineTests`, `AssetNormalizationTests`, `AssetsCommandTests`.
- The result links each declared output digest to ordered source snapshots and
  document revisions. Optional read-only runtime comparison checks a disjoint
  mirrored tree with the same path gate and an independent 64 MiB total, 32 MiB
  per file budget. Missing and divergent bytes count as drift. Equality establishes
  content identity only. Test: `AssetsCommandTests`.
- **P1.B-22 Budgets before work**: a producer run is charged for nodes and raster pixels before
  validation or raster work, the host meters output bytes, and an over-budget run is refused
  with a structured limit error. Test:
   `AssetProducerPipelineTests`, `VectorAssetProducerTests`.
- Font-directory inspection shares the bounded, non-recursive pre-pass used by review inputs.
  The pipeline retains its own policy: a font above8 MiB refuses with `RESOURCE_LIMIT`, whereas
  review inputs skip it. Manifest v1 permits 512 document occurrences, including repeats
  and up to 256 members per sprite. Aggregate byte, node, pixel and inventory limits
  still apply. Tests: `AssetPipelineTests`, `InspectedFontSetTests`.

## Invariants

- **P1.I-09 Capability-specific file gate**: every shared regular-file inspection/inventory
  names its capability from Core's I/O-free D-28 registry: pipeline/lint inputs use
  `assetPipeline`, preflight/verify use `artifactVerify`, import input uses `stillImport`,
  and native storage/lock inspection uses `nativePixels`. At S1, all six capabilities retain
  Linux x64 .NET 10 qualification; Windows x64 .NET 10 admits only pipeline and artifact
  verification unqualified (including managed pipeline output writes). Owner-approved S1 also
  admits those two capabilities unqualified on .NET10 osx-arm64 macOS26+. Every other guarded
  profile refuses with `ASSET_PLATFORM_UNSUPPORTED`, preserving the registry text before any
  write. Windows arm64, other runtime majors and Windows native reads no longer pass through.
  Vector/raster remain unguarded and unqualified off Linux x64. Tests: `PlatformRegistryTests`,
  `PlatformGateAgreementTests`, all three platform entry-point refusal classes and
  `AssetPipelineTests.PlatformGuard_FollowsTheRegistryGate`. No live availability probe is built.
- Managed macOS asset paths keep exact stored spelling for existing components and compare
  planned collisions/overlap with FormD, ordinal-ignore-case keys. Keys never replace I/O paths.
  Component inventories are bounded to 4096 entries per parent and 65536 scanned entries per
  operation. Refresh before comparing all outputs. During publication, recheck stored spelling
  after directory creation, allow for the temporary entry and record a new leaf only after
  successful rename. A full destination cannot accommodate a temporary file even for
  replacement. Unchanged ancestors keep their inventories under the quiescent workspace
  assumption. Creating many sibling directories can still exhaust the operation budget:
  each creation requires a fresh scan of the changed parent to verify stored spelling.
  Limit errors identify the budget and maximum. Tests: `AssetPathPolicyTests`,
  `AssetNormalizationTests`.

## Interface guarantees

- Asset manifest version 1: closed members, and another version is refused; a breaking change
  is a declared cutover (C-09). Schema: `src/PV.AgentGraphicDesign.Core/Assets/AssetManifest.cs`.
- The pipeline is CLI-only batch work; preflight and verify also have MCP tools.

## Failure semantics

- A malformed manifest or an unowned output path is a structured error before any write.

## Left open

- Asset manifest integration of native pixel sources.
