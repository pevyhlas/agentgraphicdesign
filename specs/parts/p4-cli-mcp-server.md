# P4 CLI and MCP server

**What it is**: two .NET global tools that load P1 in process: the `agd` command line and the
`agd-mcp` stdio MCP server · **Maturity**: validated · **Code**:
`src/PV.AgentGraphicDesign.Cli/`, `src/PV.AgentGraphicDesign.Mcp/`

## Why it exists

Agents and maintainers reach P1 only through these tools (J-01, J-03 to J-05, and the planned
J-06 to J-08). They parse
and bound arguments, call the shared service and map its result, owning no business logic
(R-01, C-04); they let an agent discover what this build can do and inspect large documents in
bounded steps (R-03, Q-03).

## Components

### Shared by both tools

P4.B-02: expose [motion](p1-core-engine/motion.md) through `design`, `guide motion`
and `agd-motion`, retaining `agd-sprites`. Limit the serialized report to 512 KiB
including both MCP text copies, before publication. The bounded thumbnail is separate.
On refusal, a `clip.frame` target narrows timeline evidence for the same edit batch.

P4.B-02: `design gallery` explicitly exports from a `.design.json` source, one reference via
`compare`, optional keyed focus, widths, themes and states, and a fresh output directory.
Publish paired PNGs and a static HTML view with a versioned digest index. Use generated
filenames and escaped text. Never embed host paths, scripts or external resources.
Return the index digest and case summaries. Use P4.B-06 result signaling on completed
failures, still publishing their evidence. Invalid requests publish nothing.
Bound the serialized result before publication, including both MCP content copies.

P4.B-02: expose shared artwork inspection, preview and revision-guarded pin replacement
through `design` on both surfaces. Project impact identifies selected slots.

P4.B-02: `design film` and the design tool expose the same bounded
film review, storyboard and explicit output modes. Discover via `agd-film`.
Both accept a previous PNG master with its independently retained index
digest for incremental production, and return the actual reuse count.
Master, checkpoint and decoded review options share the same film request.
Expose named artwork and optional viewing-size review through the same
guide, bounded result and on-disk files on both surfaces.

P4.B-02: `design matrix` reports contextual regressions and missing cases.
An explicit fresh output saves a diagnostic gallery even on a completed
negative verdict. Invalid inputs never publish. Discover via `agd-matrix`.

`design` exposes [project checks and selected asset previews](../../docs/agent-guide.md#trace-and-stage-assets)
under P4.B-02. `setup` checks the executing installation. Pin mismatch returns
a completed failing assessment. `trace` reads declarations, `stage` writes
only a fresh selection, and `link` proposes a strict detached PNG and pin.
Whole-manifest `assets build/check` stay CLI-only. Discover via `agd-workflow`.

`design` exposes the [project and capture workflows](../../docs/agent-guide.md#production-workflows)
through an offline topic index and packaged Skills. The `web` topic supplies
a paired screenshot request and the corresponding CLI example. `DesignCommandTests` and
`ProtocolTests` execute the same installed examples. The `delivery` topic
and Skill cover [delivery check and export](../../docs/delivery.md).
Comparison drift returns a failed result and prevents publication. Optional
PNG legibility advisories permit export including the offline gallery.

- **P4.B-01 Registered surface matches the manifest**: every CLI command, MCP tool and MCP
  resource is listed in the surface manifest, and the manifest lists nothing unregistered.
  Test: `CliMcpParityTests`.
- **P4.B-06 Read-only checks signal through results**: drift and verification outcomes are
  completed results with a distinct exit code or error code, never a write. This
  includes `assets check --runtime-root` and its inventory in CLI JSON. Tests:
  `PixelsCommandTests`, `AssetsCommandTests`.
- **P4.I-02 No hidden state**: no command depends on state from an earlier call other than the
  files it names; there are no sessions or unsaved edits. Enforced by: owner review.

P4.B-01, P4.B-02, P4.B-03: [contact sheets](../../docs/agent-guide.md#compare-vector-marks)
accept vector references and optional matrix conditions. The CLI stages its PNG
outside the inputs. MCP accepts closed `refs` instead of `paths` and checks the
[inline limit](../decisions/D-26.md#contact-sheet-matrix) before drawing.
Both cap the UTF-8 map at 4 MiB, including any CLI JSON indentation.
The CLI also reports map diagnostics in text mode. Test: `ContactSheetCommandTests`,
`ProtocolTests.ContactSheet_ClosedReferencesAndConditionsThroughStdio`.

### agd CLI

Reads and writes caller-chosen paths without a sandbox
([security](../architecture/security.md)); ID-based lookups use the store under
the current directory, and validation, contact sheets, asset batches and path geometry create no store (P1.B-08,
P1.B-26). The asset pipeline is CLI-only batch work.

### agd-mcp server

Speaks MCP over stdio, with one working directory as both confinement root and store root.

- **P4.B-02 Discovery**: `get_capabilities` reports the executable version, root, platform
  profile, enabled domains, limits and CLI-only operations from the running build, not a
  static list. Its I/O-free `platform` member embeds Core's D-28 projection unchanged:
  architecture, capabilities, OS/version, profile, qualified profiles and runtime version,
  ordinal keys and enum/table array order. `supportedPlatform` and `currentPlatformMatches`
  are removed, without aliases; there is no top-level qualified boolean or live probe.
  S1 reports macOS26+ arm64 .NET10 pipeline/artifact admission as unqualified, never qualified.
  Test: `ProtocolTests` (including the three explicit platform methods).
- **P4.B-03 Small previews**: vector previews default to a thumbnail no larger than 512 px
  without upscaling, explicit sizes are bounded, and every inline image is a valid base64 PNG.
  Test: `ProtocolTests`.
- **P4.B-04 Raw argument capture**: native pixel tool arguments are validated from the
  original UTF-8 request bytes before typed binding, so duplicate members, exact numeric
  spellings and the request size bound are enforced as sent; every message is bounded at
  ingress. Test: `RawCaptureIngressTests`.
- **P4.B-05 Served references match the repository**: the schema, format reference and agent
  guide resources are the embedded repository files. Test: `ProtocolTests`, `DocumentResourcesTests`.
- **P4.B-07 Object tool schemas**: every tool input schema, and every nested property, item and
  composition schema in it, is a JSON object, never a boolean schema (a boolean
  `additionalProperties` is allowed), because TypeScript MCP SDK clients reject a boolean
  subschema and drop the whole tool list. Test:
  `ProtocolTests.ToolsList_AllInputSchemas_HaveNoBooleanSubschemas`.
- **P4.I-01 MCP confinement**: every MCP path resolves beneath the working directory; parent
  traversal, outside-root paths and symbolic-link or reparse-point traversal are rejected.
  D-28's verified system aliases use their canonical spelling for roots, arguments and reported
  `workingDirectory`; other links, including ancestors above the root, stay refused. CLI display
  paths use canonical operands too. Enforced by: `PathConfinementTests`, `CanonicalConfinementTests`,
  `ProtocolTests.WorkingDirectory_ConfinesPathsCorrectly`, `CanonicalPathCommandTests`.

## Interface guarantees

- Whole-document raster file exports (`export`, `export_document`, manifest assets) use
  logical viewport overrides of 1–8192 units before scale (0.1–4). Effective sides must be
  finite and in [0.5, 8192] before nearest-pixel rounding with ties away from zero. The
  rounded area cannot exceed 64 million pixels; batch totals and inline preview caps still
  apply independently. Tests: `ExportViewportTests`, `DocumentToolsTests`, `VectorAssetProducerTests`.
- Sub-node vector and raster exports report Core bounds notes in their existing `diagnostics`
  arrays; CLI human output also prints them. Render previews retain combined bounds/render notes.
  No new command or tool; SVG font-option restrictions are unchanged.
  Tests: `ExportCommandSubNodeTests`, `ExportSubNodeToolTests`.
- Raw RGBA buffers are internal to rendering. `export` and `export_document` reject raw
  formats with `EXPORT_UNSUPPORTED`; CLI contact sheets reject non-PNG output extensions with
  `INVALID_ARGUMENTS`; MCP previews and sheets always return PNG. Rejections write no output.
  Tests: `RawRgbaRefusalCommandTests`, `RawRgbaRefusalToolsTests`.
- Command, tool and resource names: changed only by a declared cutover recorded in the
  changelog, with the manifest updated in the same change. Schema: `docs/surface-manifest.json`.
- CLI and MCP share engine operations but not argument, output, persistence or concurrency
  shapes; behavioral parity is not promised beyond the documented parity table
  (`docs/CLI_MCP_PARITY.md`).

## Failure semantics

- Failures return the shared structured error envelope (code, message, optional location);
  busy guards (P1.B-14, P1.B-25) surface as their own codes, never as a queue.
- A CLI command that fails while it is constructed (a store conflict, denied access, an I/O
  error) reports that failure's own code with exit 1, never a type-resolution error.

## Left open

- The layout of human-readable CLI output; the JSON output form is the machine contract.
- Whether the other file-path commands that never persist (`inspect`, `export`, `list`,
  `bounds`, `lint`, `sprite`, `import`) move to the store-free engine, or store resolution
  becomes lazy; today they fail with `STORE_CONFLICT` inside a store tree. Either needs its own
  architecture review.
