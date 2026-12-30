# Reusable graphics in C#

See also [runtime review](runtime-review.md) for capture, grid, component and font checks.

`FTPlus.AgentGraphicDesign.Core.Authoring` is an in-repository .NET 10 API. Reference
the Core project and keep the authoring code, input PNG and reviewed SHA-256 pin in
version control. Expansion produces ordinary vector format 1 nodes. Regenerate the
document to pick up source edits. Exporting it requires no authoring code or source PNG.

## A label with a resizable background

The function accepts a project directory and the expected 64-digit hexadecimal SHA-256
of `art/rim.png`. Use a non-interlaced RGBA8 PNG at least 7 × 7 pixels.

```csharp
using FTPlus.AgentGraphicDesign.Core.Authoring;
using FTPlus.AgentGraphicDesign.Core.Documents;
using FTPlus.AgentGraphicDesign.Core.Documents.Nodes;
using FTPlus.AgentGraphicDesign.Core.Serialization;
using FTPlus.AgentGraphicDesign.Core.Validation;

static string MakeLabels(string project, string expectedSha256)
{
    var png = LinkedPng.Load(project, "art/rim.png", expectedSha256);
    var panel = new NineSlice(3, 3, 3, 3).Expand(png,
        Guid.Parse("12000000-0000-4000-8000-000000000001"), 112, 32, NineSliceMode.Tile);
    var label = new TextNode
    {
        Id = Guid.Parse("12000000-0000-4000-8000-000000000002"),
        Order = "b0", Text = "East", Transform = new Transform { X = 10, Y = 21 },
        Style = new Style { Fill = new Fill { TokenRef = "{ink}" } }
    };
    var component = new DesignComponent(new GroupNode
    {
        Id = Guid.Parse("12000000-0000-4000-8000-000000000003"),
        Children = [panel, label]
    });
    var east = component.Instantiate(Guid.Parse("12000000-0000-4000-8000-000000000004"));
    var west = component.Instantiate(Guid.Parse("12000000-0000-4000-8000-000000000005"),
        "b0", new Dictionary<Guid, ComponentOverride> { [label.Id] = new(Text: "West") });
    west.Transform = new Transform { Y = 36 };
    var document = new Document
    {
        Id = Guid.Parse("12000000-0000-4000-8000-000000000006"), Name = "Directions",
        Tokens = new DesignTokens { Colors = new() { ["ink"] = "#202536" } },
        Canvas = new Canvas { Width = 112, Height = 68 },
        Root = new FrameNode
        {
            Id = Guid.Parse("12000000-0000-4000-8000-000000000007"),
            Width = 112, Height = 68, Children = [east, west]
        }
    };
    var result = DocumentValidator.Validate(document);
    if (!result.IsValid) throw new InvalidOperationException(result.Errors[0].Message);
    return DocumentSerializer.Serialize(document);
}
```

## Component contract

- Supply a valid subtree with fixed IDs and distinct sibling orders. `DesignComponent`
  snapshots it at AGD serialization precision. Cycles, shared nodes, duplicate IDs and
  duplicate sibling orders fail. Each instance has its own mutable subtree. The caller
  chooses a unique root ID and sibling order; descendants retain their orders and derive
  UUIDs from the instance and template node IDs. Reusing an instance ID reproduces the
  same identities. Arbitrary IDs inside extension data are opaque and stay unchanged.
- Overrides use template IDs. `Text` targets text nodes, `Visible` controls visibility,
  and `FillColor` replaces the whole fill, including any gradient or token. Other color
  and typography references keep their original names and resolve against the destination
  document. Supply its tokens and validate the assembled document.
- Per template: 4,096 nodes, 24 levels counting the root, 16 MiB canonical subtree,
  one million characters each for text and path data, 250,000 polygon points, 10,000
  gradient stops and 10,000 dash entries. Shared collections count at every use.
  The preflight also limits extension values to 65,536 JSON tokens in total, each
  token to 1,000,000 raw bytes and the sum of raw extension bytes and string lengths
  to 16,777,216. The indented UTF-8 snapshot has a separate byte limit during writing.
  Each embedded image occurrence
  counts toward 8 Mi characters of data URIs and 16,777,216 decoded pixels, including
  repetitions. Only data images accepted by `SvgResourcePolicy` are supported in
  templates. Each expansion also limits aggregate text to one million characters.
  The caller budgets the complete document across instances (default file limit 16 MiB).

## Linked inputs and slicing

`LinkedPng.Load` explicitly reads one project-relative `.png` under the asset pipeline
platform gate and path rules, including link and special-file refusal. It assumes a
quiescent local filesystem. `LinkedPng.FromBytes` takes an owned copy of supplied bytes
without file access. Both compare the pin with the captured bytes and validate structure,
CRCs and compressed samples using AGD's managed PNG decoder (10-second cooperative
decode deadline). A changed input fails with `IMAGE_HASH_MISMATCH`. This integrity check
does not establish who produced the file. `Embed(id)` snapshots the original bytes as a
PNG data URI. `CopyPixels()` gives a separate RGBA buffer for analysis.

`NineSlice(left, top, right, bottom)` measures in source pixels. All insets must be
nonnegative. A zero-width or zero-height **source** center fails. The destination must
be positive and at least as large as the opposing borders combined; equality drops the
middle band on that axis. Corners keep their size. `Stretch` maps output pixel centers
to nearest source samples; `Tile` restarts each middle band at its leading edge and
clips the last repetition. Horizontal and vertical mapping are independent. Expand again
at the desired pixel size to retain the borders when resizing.

Expansion samples one verified buffer and emits a single embedded PNG, regardless of
tile count. The native single-layer compositor canonicalizes fully transparent RGB to
zero and may round low-alpha colors. Both input and output are limited to 8,192 per
side, 4,194,304 pixels and 1,000,000 encoded bytes apiece. The resulting data URI,
dimensions and bytes are checked against `SvgResourcePolicy` before use.
