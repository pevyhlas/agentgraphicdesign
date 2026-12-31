# Semantic authoring and theme review

## Production iteration

P1.2 maps routes to [selected previews](../parts/p1-core-engine/asset-pipeline.md).
`link` verifies copies. P1.2 reviews pinned capture matrices offline.

R-14: [delivery recipes](../../docs/delivery.md) turn pinned rendered RGBA
inputs into presentation exports. Core checks PNG bytes, compiles placements,
budgets, labels and conditions, and measures supplied screenshot pairs at
original resolution. Skia samples and encodes the resulting presentation.
Optional `agd.raster-legibility.v1` measures decoded PNG renditions against
declared grounds and their widest sibling. Counts flag possible loss or merging.
Core can emit a static, index-bound gallery. These advisories never waive or
trigger a screenshot failure. See `RasterLegibilityTests`.
This operation leaves native pixel evaluation (D-19), artifact admission and
vector-reference sheets (D-26) unchanged. CLI and MCP call one design service.

R-14: [project production](../../docs/agent-guide.md#build-a-project) combines
project-owned shared component files, themes and independent native sources.
P1.1 resolves named systems via a supplied byte reader. P1.2 expands family
targets and binds dependency identities to producer settings; P1 renders with
bundled fonts. Only an independently pinned earlier generation permits reuse.
CLI and MCP share this service. A cold generation is the parity oracle.
Project renders bind the resolved properties of each compiled slot and full
pins of referenced images. Ignore unrelated pins and unused shared defaults
when computing the product identity. Revalidate
the entire selected design before reuse. Guarded edits, cached evaluations and
previews retain full theme, system and loaded manifest revisions. Text measurements and line layouts can
still be reused when their own inputs match.
The [capture operation](../../docs/agent-guide.md#compare-runtime-captures)
measures supplied runtime evidence independently of the source language.
Only screenshot comparison expands opaque RGB8 to straight RGBA8.

Owner, 31 December 2026: “p0 will be executed outside of here, lets continue with P1, P2 and P3 - lets do all of those and then do another release”.
Design-local named components expand into typed card trees with explicit slots and instance
overrides. Definition edits report affected instances. Local values win over variants and
defaults; theme policy is still checked. Compare like keys in reference screens, distinguish
measured differences from hierarchy heuristics and leave artistic judgment open. Reusable
measurements, layout and renders are bounded, process-local derivatives. Check cold parity.
The [motion format](../parts/p1-core-engine/motion.md) also produces independent PNGs.

R-14. The keyed source stays authoritative after
compilation (IN-e24fe19040e6 r1, source). Native exports are detached. Adopt the
MCP SDK 2.x defaults; do not build, pin or promise a separate legacy path.
Source: owner, conversation 2026-12-30, accepting the semantic authoring recommendation:

> yeah all of that makes sense, lets go with that - we should have language, compiler, and then engine parts, keep what we have already built and expand with tranlation to it, adopt the mcp2.0 and new language things. We don't want to support mcp1.0 if not by default. - my question is - "json" semantic language good format or something else would be better?

## Syntax decision for the first implementation

Start with strict UTF-8 JSON and a versioned schema. Source: owner, conversation 2026-12-30:

> ok, lets start with that - basically we should be able to change the language if we want to later as it compiles to engine anyway - also we can evaluate from further testing on our projects later. Please proceed with full implementation of the plan as discussed.

Treat syntax as a front end.
Keep the language's typed tree independent of JSON and engine classes. A display
string like `"icons.shield"` is literal in a title; only an asset field resolves it.
Arrays define sibling order. Object member order has no meaning. Preserve untouched
bytes on targeted edits. Reject duplicate members before binding.

The three-card example is 315 compact UTF-8 bytes; the edit inside `edits` is 60,
excluding the request envelope. A custom notation can shorten full documents but
requires its own parser, escaping, formatter and source edits. YAML adds indentation
and scalar-resolution rules. JSON works directly with MCP objects, .NET and editor
schema tooling. Revisit a text front end if trials against the same typed tree
improve successful first drafts and repeated edits, counting retries and total
context. Keep one editable source per design.

## What should be easy

Open a design from Git, change the second card's title and see the difference.
The agent supplies the words, hierarchy and art direction. AGD measures text,
places cards, manages identities, checks the theme and shows the affected area.
The agent judges the result. A build server can run the same checks with no model.

```mermaid
flowchart LR
  A[Agent or CI] --> T[P4 CLI or MCP]
  T --> L[P1.1 language]
  L --> S[P1.2 compiler]
  F[(Versioned source and theme)] <--> S
  S --> V[P1 vector engine]
  S --> C[P1 theme checks]
  V --> C
  V --> R[Preview or explicit export]
  C --> T
```

The [language](../parts/p1.1-language.md) owns source syntax and typed references.
The [compiler](../parts/p1.2-compiler.md) translates them into existing P1 engine
inputs. These are in-process parts, with no new service, renderer or datastore.
The native engine can still run independently. See the [installed guide](../../docs/agent-guide.md#semantic-authoring)
for the CLI and MCP operations.

## The editing loop

Start with a small, versioned JSON vocabulary: row, column, card, text, image, named
theme roles and explicit keys. A card expands to ordinary frames, backgrounds
and text. A row computes equal tracks after padding and gaps. Text measurement
uses the engine's font policy. Declare wrapping and report overflow; never silently
shrink type. Keep expressions, free-form scripts and arbitrary imports out of v1.

`shop.design.json` with an illustrative project theme and a selected asset:

```json
{
  "version": 1,
  "theme": "night",
  "canvas": [960, 400],
  "row": "shop",
  "padding": "space.lg",
  "gap": "space.md",
  "children": [
    {"card":"recruit","title":"Recruit","body":"Add a scout"},
    {"card":"rescue","title":"Rescue","body":"Recover a hero","icon":"icons.shield"},
    {"card":"council","title":"Council","body":"Choose a strategy"}
  ]
}
```

The card exposes `title`, `body` and optional `icon` slots. A fresh client can inspect `shop.rescue`
to obtain just its editable children, effective styles, constraints and current
source token. To try the change without writing, send this `request` to MCP `design`
with the revision returned by inspection:

```json
{
  "request": {
    "action": "preview",
    "source": "shop.design.json",
    "expected": "<token returned by inspection>",
    "edits": [{"target":"shop.rescue.title","set":{"text":"Rescue party"}}]
  }
}
```

To save with a thumbnail, set `action` to `edit` and add `"preview":true` inside
`request`. Preserve the short syntax on disk: only the second `title` changes. The compiler
maps each expanded node and finding back to the source key, slot and property.
Return the new token, directly edited keys, reflowed neighbours, bounded diagnostics,
theme delta and a thumbnail. Include whether anything was saved. Preview-only
uses the same evaluation without writes. No follow-up call per sibling or check.

## Reference and ownership rules

- Each key is local to one parent, ASCII `[A-Za-z_][A-Za-z0-9_-]*`, case-sensitive.
  Dot separates whole segments. `shop.Rescue.Title` is distinct from `shop.rescue.title`.
  Require a unique exact match from the source root. No guessing, indexes, wildcards,
  filesystem lookup or property execution. Keep property paths and theme roles separate.
- Human labels can repeat, contain dots and change language. Reordering or changing
  text preserves the stable key and generated identity. Derive engine IDs from
  versioned logical paths within a document; detect collisions. Renaming a key or
  reparenting changes the path. Report affected references; reject dangling ones.
  No implicit redirects. Restrict v1 edits to existing slots; structural changes
  use explicit source edits and revalidation.
- The versioned semantic file is authoritative for designs created this way. An
  ordinary `.agd.json` remains authoritative for existing native work. Compile in
  memory. Explicit export to a fresh native file creates an independent snapshot;
   no automatic overwrite, reverse sync, source deletion or hidden sidecar database.
   Compare the snapshot's SHA-256 with `nativeSha256` from a fresh check for drift.
- Bind edits to exact source, theme, fonts, assets and compiler version, including changes
  after a Git restore. Check again under the write guard. Validate the entire edit,
  expansion and layout before replacing a single source. Reject unknown or duplicate
  properties, stale inputs, invalid references, cycles and budget overflow with a
  location, reason and possible correction. Preserve source bytes on refusal.
   Render a requested preview before writing. On lost response inspect first.
   Preserve native vector v1 extension handling and existing revision semantics.

## Theme consistency is measurable

The theme is a versioned project input, resolved locally and pinned in the check
result. Define roles per component, slot and state. For example `card.title`
requires `type.heading` (Inter 22/700) and `ink.primary`; `space.md` is 24 px.
Compile roles to existing flat colour and typography tokens where supported.
Keep spacing, radii and role policy in the semantic layer. DTCG stays interchange.

Illustrative excerpt from the project theme, shared across designs:

```json
{
  "version": 1,
  "name": "night",
  "colors": {"surface.card":"#101828","ink.primary":"#F9FAFB","ink.muted":"#CBD5E1"},
  "type": {
    "type.heading":{"family":"Inter","size":22,"weight":700},
    "type.body":{"family":"Inter","size":16,"weight":400}
  },
  "spacing": {"space.md":24,"space.lg":32},
  "roles": {
    "card":{"background":"surface.card"},
    "card.title":{"type":"type.heading","color":"ink.primary"},
    "card.body":{"type":"type.body","color":"ink.muted"}
  }
}
```

In the compact form a string title inherits the role. Expand only an overridden
slot, for example `"title":{"text":"Rescue","type":"type.body"}`. This is a
valid type reference that violates the title policy. Removing the override
restores inheritance. Keep type errors distinct from policy violations.

1. **Intent:** check required roles and allowed overrides. A literal matching today's
   colour can still violate a required binding. Resolve aliases; reject cycles.
2. **Effective output:** compare resolved colours, type family/weight/size, gaps,
   padding, radius and alignment against the selected theme at the declared scale.
   Report font fallback, clipping and rendered contrast separately. A theme can be
   followed faithfully yet have poor contrast.
3. **Evidence:** check one design or a bounded set against the same theme revision.
   Return counts by rule, coverage and exceptions. Edits include added and resolved
   findings. A deliberate theme change requests a full recheck. Role checks cover
   semantic elements. Never infer design intent from screenshot colours.

Example finding: `shop.rescue.title · type.role · expected type.heading · found
type.body · source /children/1/title/type · suggested edit: remove override`.
Allow a narrowly scoped exception with a reason, tied to a rule, key and theme
revision. Report it. Do not silently relax the theme or auto-apply suggestions.
Return **fail** for a proven violation, **incomplete** for missing required evidence,
and **pass** only for full required coverage with no unexcepted violation.
Keep existing lint advisory; an explicit theme gate can require pass in CI.
An independent visual review uses a contact sheet grouped by component and state.
The agent flags inconsistent illustration style or hierarchy with named examples.
Keep that assessment separate from the machine verdict. A clean check does not
establish that a new shield illustration belongs with the rest of the set.

## Film review and production

Keep v1 `.film.json` separate from sprite and vector documents. The
syntax binds ordered, uniquely keyed shots at an integral rate dividing
48,000. Each declares length independently of its PNG pins. A single
still is an explicit hold. Sequences map zero-based frame numbers to
relative paths and lowercase SHA-256. Missing slots are incomplete;
changed pins, unsafe paths and malformed content refuse publication.
Compare consecutive decoded samples within each sequence. Flag duplicates,
freeze runs and large changes separately from intentional cuts. Report
exact frame/time and selected moments in an offline storyboard and sheet.

Compile frame ranges on an integer clock. Adjacent clips cut or fade
through black. Composite pinned title and caption artwork in declared
order with checked safe rectangles, linear position and opacity endpoints.
Use the presentation renderer and document sampling and alpha behavior.
Place canonical mono 48 kHz PCM16 WAV cues at exact frames; reject overlap,
overrun and silent truncation. Publish a deterministic Motion JPEG AVI
with explicit lossy warning and optional PCM, or numbered lossless PNGs
and synchronized WAV for an independent editor. Record input revision,
range and output hashes. No external executable dependency. A requested
range renders the same frames and samples as slicing the complete output.

Bound manifests to 512 KiB, 64 shots, 1,800 frames, 4K input and HD
production, 32 overlays and 32 cues. Precharge aggregate decoded and
drawn pixels, limit total bytes read and written, stream into private
staging with cancellation checks, publish once to a new directory.
Reuse the asset file gate and caller confinement for every source and
destination. Return compact counts and bounded diagnostics. CLI and MCP
share the operation. Capture, rights, acceptance and external encoding
remain project responsibilities.

## Replaceable artwork producers

`shop.rescue.icon` addresses a slot. Its value `icons.shield` addresses an asset
in a distinct project-owned input map, never a provider command. Resolve it to
preserved local PNG bytes with a reviewed digest, dimensions and provenance
reference. Use existing checks and bounded image expansion. Missing or changed
bytes block compilation. Decoding proves neither provenance nor admission.
Keep profile, framing and transparent-border checks portable. A freshly chosen
replacement changes the pin and invalidates dependents. It requires review.

Test with two independent producers and a machine with neither installed.
Keep source and theme unchanged. Identical pixels must render identically under
the same settings; a different still needs a measured diff and visual review.
No `.blend`, `bpy`, launcher, checkpoint, recipe name or provider install in the
AGD contract. The existing external producer boundary (D-09) remains intact.

## Design lessons from Blood

Adapt [Blood's compiler principles](https://blood-lang.org/), its
[agent guide](https://github.com/anomalyco/blood/blob/435f86b6fbece9955f2757d3b788169405d13067/skills/blood/SKILL.md)
and [keyed UI](https://github.com/anomalyco/blood/tree/435f86b6fbece9955f2757d3b788169405d13067/pkg/ui)
in .NET. No Blood dependency, executable source language or required compiler database.

| Principle | AGD application | Proof |
|---|---|---|
| Key paths and shared UI tokens | Address a slot by sibling keys. Centralize [ink, surface, type and scale roles](https://github.com/anomalyco/blood/tree/435f86b6fbece9955f2757d3b788169405d13067/pkg/ui/tokens). | Reorder, localize and reopen; the target and its theme binding survive. |
| Signatures and refinement types | Describe accepted slots, constraints and units. Reject a colour used as a gap or a nonpositive size before layout. | Reject `fontSzie` and list the accepted properties. |
| Derivation and offline discovery | Derive schema, task help, examples and skill references from one typed catalog. Offer bounded outline, signature, expanded view and “who uses this?” queries. | A fresh client discovers `card.title` and the uses of `type.heading` without reading every node. |
| Declared effects and failures | Separate resolving inputs, pure compilation, preview, source commit and export. Callers explicitly request writes. | Substitute test fonts and storage; dry runs cannot change files, and a refused write preserves the source. |
| Incremental compilation | Reuse text measurements within one operation. Recompile the complete design and report reflow. | Compare with a fresh compile. Measure larger workloads before adding dependency-based caching. |
| Property tests and counterexamples | Exercise at most eight requested combinations of themes, states and widths. Vary copy in the source. | Report each case, including failed layouts and uncovered slots. Widths run in ascending order to expose the smallest tested failure. |

First prove correctness by full compilation. Introduce reuse only after measuring
the edit loop. Editing a string, changing a shared role and changing a component
signature have different impact; a thumbnail limited to the edited node can hide
reflow elsewhere. A theme example: change `ink.primary` and list every affected
title, then show the first failing combination of theme, state and width.

## Skills and MCP

P4 serves short, package-owned skills for composing a layout, revising a target
and reviewing theme drift. Each names the decision the agent must make, one
worked example and when to stop. Project them from the tested guide and task
catalog in [D-29](../decisions/D-29.md). No consumer skill installation, shell
sequences or alternate skill-owned defaults. Serve only shipped operations.
The same deterministic P1 checks work over CLI without a skills-aware client.

Apply D-18 to SDK v2. Keep stdio, original argument bytes before binding,
object schemas, root confinement and limits. Exercise `server/discover`, direct
requests and observe built-in negotiation only. Skills are optional, capability-gated
resources with static manifests. Test catalog and file consistency. A skill cannot
grant permissions or load project-authored instructions. See [SDK evidence](../observed.md).
