using FTPlus.AgentGraphicDesign.Core.Documents;
using FTPlus.AgentGraphicDesign.Core.Documents.Nodes;
using FTPlus.AgentGraphicDesign.Core.Serialization;
using FTPlus.AgentGraphicDesign.Core.Tokens;
using Xunit;

namespace FTPlus.AgentGraphicDesign.Core.Tests.Tokens;

public sealed class ColorVariantTests
{
    private readonly TokenService _tokens = new();

    private static Document Fixture() => new()
    {
        Id = Guid.NewGuid(),
        Root = new FrameNode { Width = 100, Height = 100 },
        Tokens = new DesignTokens { Colors = new() { ["ink"] = "#4080c080", ["alias"] = "{ink}" } }
    };

    [Fact]
    public void GradientStopsSnapshotTheResolvedPalette()
    {
        var doc = Fixture();
        var stop = _tokens.CreateGradientStop(doc, "alias", 0.25, 0.75);
        doc.Tokens!.Colors!["ink"] = "#abc";
        Assert.Equal("#4080c080", stop.Color);
        Assert.Equal(0.25, stop.Offset);
        Assert.Equal(0.75, stop.Opacity);
        Assert.Equal("#abc", _tokens.CreateGradientStop(doc, "alias", 1).Color);
        Assert.Throws<DocumentEngineException>(() => _tokens.CreateGradientStop(doc, "missing", 0));
        Assert.Throws<DocumentEngineException>(() => _tokens.CreateGradientStop(doc, "ink", double.NaN));
        Assert.Throws<DocumentEngineException>(() => _tokens.CreateGradientStop(doc, "ink", 0, 2));
        doc.Tokens.Colors["ink"] = "invalid literal";
        Assert.Equal(EngineErrors.InvalidProperty, Assert.Throws<DocumentEngineException>(() =>
            _tokens.CreateGradientStop(doc, "alias", 0)).Code);
    }

    [Fact]
    public void ColorSnapshotRejectsCyclesBeforeSerialization()
    {
        var doc = Fixture();
        doc.Root.Children.Add(doc.Root);
        Assert.Throws<DocumentEngineException>(() =>
            _tokens.CreateColorVariant(doc, new Dictionary<string, string> { ["ink"] = "#abc" }));
        Assert.Equal(1, doc.Revn);
    }

    [Fact]
    public void ColorSnapshotsPreserveAliasesAndShareNoMutableState()
    {
        var doc = Fixture();
        doc.Root.Children.Add(new TextNode { Text = "Heading", Style = new Style { Fill = new Fill { TokenRef = "alias" } } });
        var original = DocumentSerializer.Serialize(doc);
        var replacements = new Dictionary<string, string> { ["ink"] = "#abc" };
        var first = _tokens.CreateColorVariant(doc, replacements);
        var second = _tokens.CreateColorVariant(doc, replacements);
        Assert.Equal(DocumentSerializer.Serialize(first), DocumentSerializer.Serialize(second));
        Assert.Equal(2, first.Revn);
        Assert.Equal("#abc", _tokens.ResolveColorRef(first, "{alias}"));
        first.Root.Children.Clear();
        first.Tokens!.Colors!.Clear();
        Assert.Single(second.Root.Children);
        Assert.Equal("#abc", _tokens.ResolveColorRef(second, "{alias}"));
        Assert.Equal(original, DocumentSerializer.Serialize(doc));
        replacements.Add("unknown", "#fff");
        Assert.Throws<DocumentEngineException>(() => _tokens.CreateColorVariant(doc, replacements));
        Assert.Equal(original, DocumentSerializer.Serialize(doc));
    }

    [Fact]
    public void GeneratesLiteralVariantsInOneRevisionAndRepeatsWithoutDrift()
    {
        var doc = Fixture();
        ColorVariant[] variants = [new("light", .5), new("dark", -.5), new("faint", Opacity: .5)];
        var result = _tokens.GenerateColorVariants(doc, "alias", variants);
        Assert.Equal(["dark", "faint", "light"], result.Keys);
        Assert.Equal("#20406080", result["dark"]);
        Assert.Equal("#4080c040", result["faint"]);
        Assert.Equal("#a0c0e080", result["light"]);
        Assert.Equal(2, doc.Revn);
        _tokens.GenerateColorVariants(doc, "alias", variants);
        Assert.Equal(2, doc.Revn);
        Assert.Equal("{ink}", doc.Tokens!.Colors!["alias"]);
        Assert.Equal(result["light"], doc.Tokens.Colors["light"]);
    }

    [Fact]
    public void InvalidBatchOrConflictDoesNotPublishEarlierVariants()
    {
        var doc = Fixture();
        foreach (var invalid in new ColorVariant[]
        {
            new("bad name"), new("bad", double.NaN), new("bad", Opacity: 2), new("ok"), new("alias"), new("ink", 1)
        })
            Assert.Throws<DocumentEngineException>(() =>
                _tokens.GenerateColorVariants(doc, "alias", [new("ok"), invalid], overwrite: true));
        Assert.Throws<DocumentEngineException>(() =>
            _tokens.GenerateColorVariants(doc, "ink", [new("ok"), new("alias")]));
        Assert.Throws<DocumentEngineException>(() =>
            _tokens.GenerateColorVariants(doc, "absent", [new("ok")]));
        Assert.Equal(1, doc.Revn);
        Assert.Equal(2, doc.Tokens!.Colors!.Count);
        Assert.Equal("#4080c080", doc.Tokens.Colors["ink"]);
    }
}
