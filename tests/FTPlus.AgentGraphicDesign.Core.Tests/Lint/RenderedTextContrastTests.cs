using FTPlus.AgentGraphicDesign.Core.Artifacts;
using FTPlus.AgentGraphicDesign.Core.Authoring;
using FTPlus.AgentGraphicDesign.Core.Documents;
using FTPlus.AgentGraphicDesign.Core.Documents.Nodes;
using FTPlus.AgentGraphicDesign.Core.Lint;
using FTPlus.AgentGraphicDesign.Core.Serialization;
using FTPlus.AgentGraphicDesign.Core.Tests.Pixels;
using FTPlus.AgentGraphicDesign.Skia;
using Xunit;

namespace FTPlus.AgentGraphicDesign.Core.Tests.Lint;

public sealed class RenderedTextContrastTests
{
    private static readonly SkiaRenderer Renderer = new();

    private static (Document Scene, TextNode Label) Fixture()
    {
        var text = new TextNode
        {
            Order = "a1",
            Text = "HHHH",
            FontSize = 42,
            Transform = new Transform { X = 5, Y = 4 },
            Style = new Style { Fill = new Fill { Color = "#000" } }
        };
        return (new Document
        {
            Id = Guid.NewGuid(),
            Canvas = new Canvas { Width = 160, Height = 64 },
            Root = new FrameNode { Width = 160, Height = 64, Children = [text] }
        }, text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MixedBackgroundCountsMatchingInkAndContrastingInk(bool image)
    {
        var (scene, label) = Fixture();
        Node backdrop = new PathNode
        {
            D = "M0 0 H64 V64 H0 Z",
            Style = new Style { Fill = new Fill { Color = "#000000" } }
        };
        if (image)
        {
            var png = StillImportFixture.Png(1, 1, [0, 0, 0, 255]);
            backdrop = new ImageNode
            {
                Width = 64,
                Height = 64,
                Src = "data:image/png;base64," + Convert.ToBase64String(png)
            };
        }
        scene.Root.Children.Add(backdrop);
        var before = DocumentSerializer.Serialize(scene);
        var result = RenderedTextContrast.Assess(scene, label.Id, Renderer, "#fff");

        Assert.False(result.Passed);
        Assert.Equal(1d, result.MinimumRatio);
        Assert.InRange(result.BelowThreshold, 1, result.Samples - 1);
        Assert.InRange(result.WorstX!.Value, 5, 63);
        Assert.Equal(before, DocumentSerializer.Serialize(scene));
    }

    [Fact]
    public void CyclicDocumentIsRejectedBeforeSerialization()
    {
        var (scene, label) = Fixture();
        scene.Root.Children.Add(scene.Root);
        Assert.Throws<DocumentEngineException>(() => RenderedTextContrast.Assess(scene, label.Id, Renderer, "#fff"));
    }

    [Theory]
    [InlineData(8192.1, 1)]
    [InlineData(4096, 2049)]
    public void RefusesExcessiveSideBeforeRoundingAndContrastPixelBudget(double width, double height)
    {
        var (scene, label) = Fixture();
        scene.Canvas.Width = width;
        scene.Canvas.Height = height;
        Assert.Equal(EngineErrors.ResourceLimit, Assert.Throws<DocumentEngineException>(() =>
            RenderedTextContrast.Assess(scene, label.Id, Renderer, "#fff")).Code);
    }

    [Fact]
    public void ValidHeadersCannotHideCorruptSamplesOrUnsupportedCodecs()
    {
        var (scene, label) = Fixture();
        var corrupt = StillImportFixture.Png(1, 1, [0, 0, 0, 255], badAdler: true);
        var image = new ImageNode
        {
            Width = 64,
            Height = 64,
            Src = "data:image/png;base64," + Convert.ToBase64String(corrupt)
        };
        scene.Root.Children.Add(image);
        Assert.Equal(ArtifactDescriptorContract.PngInvalid, Assert.Throws<DocumentEngineException>(() =>
            RenderedTextContrast.Assess(scene, label.Id, Renderer, "#fff")).Code);
        image.Src = "data:image/gif;base64,R0lGODlhAQABAIAAAAAAAP///ywAAAAAAQABAAACAUwAOw==";
        Assert.Equal(ArtifactDescriptorContract.ProfileUnsupported, Assert.Throws<DocumentEngineException>(() =>
            RenderedTextContrast.Assess(scene, label.Id, Renderer, "#fff")).Code);
    }

    [Fact]
    public void RepeatedSourcesChargeOriginalPixelsForEachOccurrenceAndPass()
    {
        var (scene, label) = Fixture();
        var png = StillImportFixture.Png(1, 1, [0, 0, 0, 255]);
        var texture = LinkedPng.FromBytes(png, StillImportFixture.Hash(png));
        var src = new NineSlice().Expand(texture, Guid.NewGuid(), 1024, 1024).Src;
        // Five one-pixel destinations cost 5 × 1024² × 7 source pixels.
        foreach (var order in new[] { "a2", "a3", "a4", "a5", "a6" })
            scene.Root.Children.Add(new ImageNode { Order = order, Width = 1, Height = 1, Src = src });
        var error = Assert.Throws<DocumentEngineException>(() =>
            RenderedTextContrast.Assess(scene, label.Id, Renderer, "#fff"));
        Assert.Equal(EngineErrors.ResourceLimit, error.Code);
        Assert.Contains("source pixel budget", error.Message);
        scene.Root.Children[^1].Visible = false;
        Assert.True(RenderedTextContrast.Assess(scene, label.Id, Renderer, "#fff").Passed);
    }

    [Fact]
    public void GroundAndTextOpacityAffectActualContrast()
    {
        var (scene, label) = Fixture();
        var white = RenderedTextContrast.Assess(scene, label.Id, Renderer, "#fff", minimumCoverage: 255);
        Assert.True(white.Passed);
        Assert.Equal(21d, white.MinimumRatio);
        var black = RenderedTextContrast.Assess(scene, label.Id, Renderer, ground: "#000");
        Assert.Equal("indistinguishable", black.Status);
        Assert.False(black.Passed);
        Assert.Equal(black.Samples, black.BelowThreshold);
        label.Style!.Opacity = .2;
        var faint = RenderedTextContrast.Assess(scene, label.Id, Renderer, "#fff", minimumCoverage: 255);
        Assert.True(faint.Samples > 0);
        Assert.False(faint.Passed);
        Assert.InRange(faint.MinimumRatio!.Value, 1.5, 1.7);
    }

    [Fact]
    public void IndependentlySuppressesOnlyTheSelectedTextAtOutputScale()
    {
        var (scene, label) = Fixture();
        scene.Canvas.Background = "#fff";
        var other = new TextNode
        {
            Order = "a0",
            Text = label.Text,
            FontSize = label.FontSize,
            Transform = new Transform { X = 5, Y = 4 },
            Style = new Style { Fill = new Fill { Color = "#000" } }
        };
        scene.Root.Children.Add(other);
        var result = RenderedTextContrast.Assess(scene, label.Id, Renderer, "#000", scale: 2, minimumCoverage: 255);
        Assert.Equal("indistinguishable", result.Status);
        Assert.True(result.Samples > 0);
        Assert.Equal(1d, result.MinimumRatio);
        Assert.Equal("#000000", result.Ground);
        Assert.Equal(2, result.Scale);
        other.Visible = false;
        var alone = RenderedTextContrast.Assess(scene, label.Id, Renderer, "#000", scale: 2, minimumCoverage: 255);
        Assert.Equal("measured", alone.Status);
        Assert.Equal(result.Samples, alone.Samples);
        Assert.Equal(21d, alone.MinimumRatio);
    }

    [Fact]
    public void OcclusionAndHiddenTextDoNotPassVacuously()
    {
        var (scene, label) = Fixture();
        scene.Root.Children.Add(new RectangleNode
        {
            Order = "a2",
            Width = 160,
            Height = 64,
            Style = new Style { Fill = new Fill { Color = "#fff" } }
        });
        var covered = RenderedTextContrast.Assess(scene, label.Id, Renderer, "#fff");
        Assert.False(covered.Passed);
        Assert.Equal("occluded", covered.Status);
        Assert.Null(covered.MinimumRatio);
        scene.Root.Children.RemoveAt(1);
        label.Visible = false;
        Assert.Equal("insufficientSamples", RenderedTextContrast.Assess(scene, label.Id, Renderer, "#fff").Status);
    }

    [Fact]
    public void RefusesInvalidInputsBeforeRendering()
    {
        var (scene, label) = Fixture();
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            RenderedTextContrast.Assess(scene, label.Id, Renderer, "#fff", double.NaN));
        Assert.Throws<DocumentEngineException>(() =>
            RenderedTextContrast.Assess(scene, label.Id, Renderer, "#fff8"));
        Assert.Throws<OperationCanceledException>(() =>
            RenderedTextContrast.Assess(scene, label.Id, Renderer, "#fff", cancellationToken: new(true)));
        Assert.Equal(EngineErrors.ResourceLimit, Assert.Throws<DocumentEngineException>(() =>
            RenderedTextContrast.Assess(scene, label.Id, Renderer, "#fff", scale: 50)).Code);
        scene.Root.Children.Add(new ImageNode { Src = "missing.png", Width = 8, Height = 8 });
        Assert.Equal(EngineErrors.InvalidProperty, Assert.Throws<DocumentEngineException>(() =>
            RenderedTextContrast.Assess(scene, label.Id, Renderer, "#fff")).Code);
    }
}
