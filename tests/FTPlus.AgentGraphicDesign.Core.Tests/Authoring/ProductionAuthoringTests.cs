using System.Text;
using System.Text.Json;
using FTPlus.AgentGraphicDesign.Core.Artifacts;
using FTPlus.AgentGraphicDesign.Core.Authoring;
using FTPlus.AgentGraphicDesign.Core.Documents;
using FTPlus.AgentGraphicDesign.Core.Documents.Nodes;
using FTPlus.AgentGraphicDesign.Core.Import;
using FTPlus.AgentGraphicDesign.Core.Platform;
using FTPlus.AgentGraphicDesign.Core.Rendering;
using FTPlus.AgentGraphicDesign.Core.Serialization;
using FTPlus.AgentGraphicDesign.Core.Tests.Pixels;
using FTPlus.AgentGraphicDesign.Core.Validation;
using Xunit;

namespace FTPlus.AgentGraphicDesign.Core.Tests.Authoring;

public sealed class ProductionAuthoringTests
{
    private sealed class TemporaryDirectory : IDisposable
    {
        private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("agd-authoring-");
        public string Path => _root.FullName;
        public void Dispose() => _root.Delete(recursive: true);
    }

    [Fact]
    public void InstancesAreIndependentStableAndRoundTripAsStandardNodes()
    {
        var title = new TextNode { Text = "East", Style = new Style { Fill = new Fill { Color = "#123456" } } };
        var template = new GroupNode { Children = [title] };
        var component = new DesignComponent(template);
        title.Text = "Changed";
        var firstId = Guid.NewGuid();
        var first = Assert.IsType<GroupNode>(component.Instantiate(firstId));
        var second = Assert.IsType<GroupNode>(component.Instantiate(Guid.NewGuid(), "b0",
            new Dictionary<Guid, ComponentOverride> { [title.Id] = new("West", "#abcdef", false) }));
        var a = Assert.IsType<TextNode>(Assert.Single(first.Children));
        var b = Assert.IsType<TextNode>(Assert.Single(second.Children));
        Assert.Equal("East", a.Text);
        Assert.Equal("West", b.Text);
        Assert.False(b.Visible);
        Assert.True(a.Visible);
        Assert.Equal("#abcdef", b.Style!.Fill!.Color);
        Assert.NotEqual(a.Id, b.Id);
        Assert.Equal(firstId, first.Id);
        Assert.Equal(DocumentSerializer.SerializeSubtree(first), DocumentSerializer.SerializeSubtree(component.Instantiate(firstId)));
        a.Style!.Fill!.Color = "#fff";
        var fresh = Assert.IsType<GroupNode>(component.Instantiate(firstId));
        Assert.Equal("#123456", fresh.Children[0].Style!.Fill!.Color);
        RoundTrip(first, second);
    }

    [Fact]
    public void TokenReferencesStayBoundToTheDestinationUnlessReplaced()
    {
        var source = new TextNode
        {
            Style = new Style { Fill = new Fill { TokenRef = "{ink}" } },
            TypographyTokenRef = "caption"
        };
        var component = new DesignComponent(source);
        var instance = Assert.IsType<TextNode>(component.Instantiate(Guid.NewGuid()));
        Assert.Equal("caption", instance.TypographyTokenRef);
        Assert.Equal("{ink}", instance.Style!.Fill!.TokenRef);
        var changed = component.Instantiate(Guid.NewGuid(),
            overrides: new Dictionary<Guid, ComponentOverride> { [source.Id] = new(FillColor: "#aaa") });
        Assert.Null(changed.Style!.Fill!.TokenRef);
        Assert.Equal("{ink}", source.Style.Fill.TokenRef);
    }

    [Fact]
    public void SharedPreflightRejectsCyclesAndRepeatedNodeReferences()
    {
        var group = new GroupNode();
        group.Children.Add(group);
        Assert.Throws<DocumentEngineException>(() => AuthoringBounds.Check(group));
        var child = new RectangleNode();
        group.Children = [new GroupNode { Children = [child] }, new GroupNode { Children = [child] }];
        Assert.Throws<DocumentEngineException>(() => AuthoringBounds.Check(group));
    }

    [Fact]
    public void EveryUseOfAnExtensionValueCountsBeforeSnapshotting()
    {
        var value = JsonSerializer.SerializeToElement(new string('x', 900_000));
        var shared = new Dictionary<string, JsonElement> { ["payload"] = value };
        var group = new GroupNode();
        for (int i = 0; i < 4; i++)
        {
            group.Children.Add(new RectangleNode
            {
                Order = FormattableString.Invariant($"a{i}"),
                ExtensionData = shared,
                Transform = new Transform { ExtensionData = shared },
                Style = new Style
                {
                    ExtensionData = shared,
                    Fill = new Fill { ExtensionData = shared },
                    Stroke = new Stroke { ExtensionData = shared }
                }
            });
        }
        Assert.Equal(EngineErrors.ResourceLimit, Assert.Throws<DocumentEngineException>(() => AuthoringBounds.Check(group)).Code);
        Assert.Equal(EngineErrors.ResourceLimit, Assert.Throws<DocumentEngineException>(() => new DesignComponent(group)).Code);
    }

    [Fact]
    public void ChargesSharedGeometryGradientAndDashCollectionsPerUse()
    {
        var points = Enumerable.Repeat(new Point(), 125_001).ToList();
        var gradient = new LinearGradient { Stops = Enumerable.Repeat(new GradientStop(), 5001).ToList() };
        var stroke = new Stroke { DashArray = new double[5001] };
        foreach (var group in new[]
        {
            new GroupNode { Children = [new PolygonNode { Points = points }, new PolygonNode { Points = points }] },
            new GroupNode { Style = new Style { Stroke = stroke }, Children = [new LineNode { Style = new Style { Stroke = stroke } }] },
            new GroupNode
            {
                Style = new Style { Fill = new Fill { Gradient = gradient } },
                Children = [new RectangleNode { Style = new Style { Fill = new Fill { Gradient = gradient } } }]
            }
        })
            Assert.Equal(EngineErrors.ResourceLimit, Assert.Throws<DocumentEngineException>(() => AuthoringBounds.Check(group)).Code);
    }

    [Fact]
    public void IndentationCountsAgainstTheCanonicalByteLimit()
    {
        Node node = new PolygonNode { Points = Enumerable.Repeat(new Point(), 50_000).ToList() };
        for (int i = 1; i < DesignComponent.MaxDepth; i++)
            node = new GroupNode { Children = [node] };
        Assert.Equal(EngineErrors.ResourceLimit, Assert.Throws<DocumentEngineException>(() => new DesignComponent(node)).Code);
    }

    [Fact]
    public void BoundedCaptureMatchesCanonicalBytesIncludingExtensionData()
    {
        var node = new GroupNode
        {
            Name = "Trail <3",
            Children = [new RectangleNode { Width = 1.234567, Height = 10 }],
            ExtensionData = new() { ["notes"] = JsonSerializer.SerializeToElement(new string('é', 10_000)) }
        };
        AuthoringBounds.Check(node);
        Assert.Equal(DocumentSerializer.SerializeSubtree(node), Encoding.UTF8.GetString(AuthoringBounds.CaptureChecked(node).Span));
    }

    [Fact]
    public void RejectsExcessDepthCountAndInvalidSiblingOrders()
    {
        var node = new GroupNode();
        for (int i = 0; i < DesignComponent.MaxDepth; i++)
            node = new GroupNode { Children = [node] };
        Assert.Equal(EngineErrors.ResourceLimit, Assert.Throws<DocumentEngineException>(() => new DesignComponent(node)).Code);
        var wide = new GroupNode();
        for (int i = 0; i < DesignComponent.MaxNodes; i++)
            wide.Children.Add(new RectangleNode { Order = FormattableString.Invariant($"a{i:D4}") });
        Assert.Equal(EngineErrors.ResourceLimit, Assert.Throws<DocumentEngineException>(() => new DesignComponent(wide)).Code);
        wide.Children = [new RectangleNode(), new RectangleNode()];
        Assert.Equal(EngineErrors.InvalidProperty, Assert.Throws<DocumentEngineException>(() => new DesignComponent(wide)).Code);
    }

    [Fact]
    public void CountsRepeatedImageBytesAndPixelsAndRejectsUnresolvedPaths()
    {
        Assert.Throws<DocumentEngineException>(() => new DesignComponent(new ImageNode { Src = "local.png" }));
        byte[] png = Grid();
        var linked = LinkedPng.FromBytes(png, StillImportFixture.Hash(png));
        var data = linked.Embed(Guid.NewGuid()).Src;
        var padded = data.PadRight(1_200_000);
        var group = new GroupNode();
        for (int i = 0; i < 7; i++)
            group.Children.Add(new ImageNode { Src = padded, Order = FormattableString.Invariant($"a{i}") });
        Assert.Equal(EngineErrors.ResourceLimit, Assert.Throws<DocumentEngineException>(() => new DesignComponent(group)).Code);
        var large = new NineSlice().Expand(linked, Guid.NewGuid(), 2048, 2048, NineSliceMode.Tile);
        foreach (var child in group.Children.Cast<ImageNode>())
            child.Src = large.Src;
        Assert.Equal(EngineErrors.ResourceLimit, Assert.Throws<DocumentEngineException>(() => new DesignComponent(group)).Code);
    }

    [Fact]
    public void RejectsCyclesDuplicateIdsAndMistargetedOverrides()
    {
        var group = new GroupNode();
        group.Children.Add(group);
        Assert.Throws<DocumentEngineException>(() => new DesignComponent(group));
        group.Children = [new RectangleNode { Id = group.Id }];
        Assert.Throws<DocumentEngineException>(() => new DesignComponent(group));
        group.Children.Clear();
        var component = new DesignComponent(group);
        Assert.Throws<DocumentEngineException>(() => component.Instantiate(Guid.NewGuid(),
            overrides: new Dictionary<Guid, ComponentOverride> { [group.Id] = new(Text: "wrong kind") }));
        Assert.Throws<DocumentEngineException>(() => component.Instantiate(Guid.NewGuid(),
            overrides: new Dictionary<Guid, ComponentOverride> { [Guid.NewGuid()] = new(Visible: false) }));
    }

    [Theory]
    [InlineData(NineSliceMode.Stretch, new int[] { 0, 1, 1, 2, 2, 2, 3 })]
    [InlineData(NineSliceMode.Tile, new int[] { 0, 1, 2, 1, 2, 1, 3 })]
    public void EveryCornerEdgeAndInteriorSampleMatches(NineSliceMode mode, int[] expected)
    {
        byte[] png = Grid();
        var source = LinkedPng.FromBytes(png, StillImportFixture.Hash(png));
        var slice = new NineSlice(1, 1, 1, 1);
        var image = slice.Expand(source, Guid.NewGuid(), 7, 7, mode);
        Assert.Equal(image.Src, slice.Expand(source, image.Id, 7, 7, mode).Src);
        var pixels = Decode(image);
        for (int y = 0; y < 7; y++)
            for (int x = 0; x < 7; x++)
                Assert.Equal((byte)(expected[y] * 4 + expected[x]), pixels[4 * (y * 7 + x)]);
        RoundTrip(image);
    }

    [Fact]
    public void InsetsMayTouchAtDestinationButCannotOverlapOrOverflow()
    {
        byte[] png = Grid();
        var source = LinkedPng.FromBytes(png, StillImportFixture.Hash(png));
        var slice = new NineSlice(1, 2, 2, 1);
        var id = Guid.NewGuid();
        var pixels = Decode(slice.Expand(source, id, 3, 3));
        Assert.Equal(new byte[] { 0, 2, 3, 4, 6, 7, 12, 14, 15 }, pixels.Where((_, i) => i % 4 == 0));
        Assert.Throws<DocumentEngineException>(() => slice.Expand(source, id, 2, 8));
        Assert.Throws<DocumentEngineException>(() => new NineSlice(int.MaxValue, 0, 2, 0).Expand(source, id, 8, 8));
        Assert.Throws<DocumentEngineException>(() => new NineSlice(0, 0, 4, 0).Expand(source, id, 8, 8));
        Assert.Throws<DocumentEngineException>(() => slice.Expand(source, id, 8, 8, (NineSliceMode)99));
        Assert.Equal(EngineErrors.ResourceLimit,
            Assert.Throws<DocumentEngineException>(() => slice.Expand(source, id, 8192, 8192)).Code);
    }

    [Fact]
    public void InputBytesAreOwnedCheckedAndFullyDecoded()
    {
        byte[] png = Grid();
        string pin = StillImportFixture.Hash(png);
        var source = LinkedPng.FromBytes(png, pin);
        png[0] = 0;
        var image = source.Embed(Guid.NewGuid());
        Assert.Equal(new RgbaPixel(0, 20, 33, 255), source.CopyPixels().Pixel(0, 0));
        Assert.Equal(pin, StillImportFixture.Hash(Convert.FromBase64String(image.Src.Split(',')[1])));
        Assert.Equal("IMAGE_HASH_MISMATCH", Assert.Throws<DocumentEngineException>(() => LinkedPng.FromBytes(png, pin)).Code);
        var corrupt = StillImportFixture.Png(1, 1, [1, 2, 3, 255], badAdler: true);
        Assert.Throws<DocumentEngineException>(() => LinkedPng.FromBytes(corrupt, StillImportFixture.Hash(corrupt)));
        Assert.Throws<DocumentEngineException>(() => LinkedPng.FromBytes(new byte[SvgResourcePolicy.MaxDecodedImageBytes + 1], pin));
        RoundTrip(image);
    }

    [Fact]
    public void FileLinksStayUnderProjectAndAreCheckedOnEveryLoad()
    {
        using var root = new TemporaryDirectory();
        var path = Path.Combine(root.Path, "edge.png");
        var png = Grid();
        var pin = StillImportFixture.Hash(png);
        File.WriteAllBytes(path, png);
        if (!PlatformProfile.Current.GateAdmits(PlatformCapability.AssetPipeline))
        {
            Assert.Equal(EngineErrors.AssetPlatformUnsupported,
                Assert.Throws<DocumentEngineException>(() => LinkedPng.Load(root.Path, "edge.png", pin)).Code);
            return;
        }
        var linked = LinkedPng.Load(root.Path, "edge.png", pin);
        Assert.Equal(pin, linked.Sha256);
        Assert.DoesNotContain(root.Path, linked.Embed(Guid.NewGuid()).Src);
        foreach (var invalid in new[] { "../edge.png", path, "https://example.invalid/x.png", "missing.png" })
        {
            var error = Assert.Throws<DocumentEngineException>(() => LinkedPng.Load(root.Path, invalid, pin));
            Assert.DoesNotContain(root.Path, error.Message);
        }
        if (!OperatingSystem.IsWindows())
        {
            File.CreateSymbolicLink(Path.Combine(root.Path, "alias.png"), path);
            Assert.Throws<DocumentEngineException>(() => LinkedPng.Load(root.Path, "alias.png", pin));
        }
        File.WriteAllBytes(path, [0]);
        Assert.Equal("IMAGE_HASH_MISMATCH",
            Assert.Throws<DocumentEngineException>(() => LinkedPng.Load(root.Path, "edge.png", pin)).Code);
    }

    private static byte[] Grid() => StillImportFixture.Png(4, 4,
        Enumerable.Range(0, 16).SelectMany(i => new byte[] { (byte)i, 20, 33, 255 }).ToArray());

    private static byte[] Decode(ImageNode image)
    {
        Assert.True(SvgResourcePolicy.TryGetSafeImageHref(image.Src, out _, out _));
        byte[] png = Convert.FromBase64String(image.Src.Split(',')[1]);
        PngStructure.Validate(png, (int)image.Width, (int)image.Height);
        return PngRgbaVerifier.DecodeOwned(png, (int)image.Width, (int)image.Height, () => { }, _ => { }).Rgba;
    }

    private static void RoundTrip(params Node[] children)
    {
        var doc = new Document
        {
            Id = Guid.NewGuid(),
            Name = "Compass",
            Root = new FrameNode { Width = 128, Height = 128, Children = [.. children] },
            Canvas = new Canvas { Width = 128, Height = 128 }
        };
        var json = DocumentSerializer.Serialize(doc);
        var restored = Assert.IsType<Document>(DocumentSerializer.Deserialize(json));
        Assert.True(DocumentValidator.Validate(restored).IsValid);
        Assert.Equal(json, DocumentSerializer.Serialize(restored));
    }
}
