using PV.AgentGraphicDesign.Core.Documents;
using PV.AgentGraphicDesign.Core.Documents.Nodes;
using PV.AgentGraphicDesign.Core.Layout;
using PV.AgentGraphicDesign.Core.Rendering;
using PV.AgentGraphicDesign.Core.Serialization;
using PV.AgentGraphicDesign.Core.Tests.Schema;
using PV.AgentGraphicDesign.Skia;
using SkiaSharp;
using Xunit;

namespace PV.AgentGraphicDesign.Core.Tests.Rendering;

public sealed class MatrixContactSheetTests
{
    private static IRenderSession Open() => new SkiaRenderer().OpenSession(
        InspectedFontSet.Inspect([], AppContext.BaseDirectory, false, default));

    [Theory]
    [InlineData("wide-100x30", 64, 19, .64, 63)]
    [InlineData("wide-10x3", 128, 38, 12.8, 127)]
    public void MagnifiedSamplesMatchDirectExportRatherThanRefittingRoundedSide(
        string fixture, int width, int height, double scale, int refittedWidth)
    {
        var path = Path.Combine(JsonSchemaContractTests.FindRepositoryRoot(), "tests", "Fixtures",
            "legacy-contact-sheet", "documents", fixture + ".agd.json");
        var source = DocumentSerializer.Deserialize(File.ReadAllText(path))!;
        source.Canvas.Background ??= "#fedabc";
        var before = DocumentSerializer.Serialize(source);
        var renderer = new SkiaRenderer();
        RenderOptions options = new() { SystemFonts = false, Scale = scale, Format = RenderFormat.Rgba8 };
        var direct = RgbaImage.FromRender(renderer.Render(source, options));
        Assert.Equal((width, height), (direct.Width, direct.Height));
        var refit = renderer.Render(source, options with { Scale = height / source.Canvas.Height });
        Assert.Equal(refittedWidth, refit.Width);
        var plan = MatrixSheet.Plan([new(source.Canvas.Width, source.Canvas.Height, fixture)],
            [new(SheetSize.Fit, Zoom: 3), new(SheetSize.Edge, width)], new(width, Gap: 1));
        using var session = Open();
        var result = SkiaContactSheetRenderer.RenderMatrix(plan, _ => source, session, false, false, default);
        using var bitmap = SKBitmap.Decode(result.Png);
        Assert.Equal((4 * width + 3, 3 * height + 2), (bitmap.Width, bitmap.Height));
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var sample = direct.Pixel(x, y);
                var expected = new SKColor(sample.R, sample.G, sample.B, 255);
                Assert.Equal(expected, bitmap.GetPixel(2 + width * 3 + x, 1 + height + y));
                for (var dy = 0; dy < 3; dy++)
                    for (var dx = 0; dx < 3; dx++)
                        Assert.Equal(expected, bitmap.GetPixel(1 + x * 3 + dx, 1 + y * 3 + dy));
            }
        Assert.Equal(before, DocumentSerializer.Serialize(source));
    }

    [Theory]
    [InlineData(false, "#101011")]
    [InlineData(true, "#fafaff")]
    public void CheckerIsCellRelativeAndGroundReplacesCanvasAcrossTheFullCell(bool labels, string sheet)
    {
        var source = new Document
        {
            Canvas = new Canvas { Width = 9, Height = 6, Background = "#0000ff" },
            Root = new FrameNode
            {
                Width = 9,
                Height = 6,
                Children = [new RectangleNode { Width = 8, Height = 6, Style = new Style { Fill = new Fill { Color = "#ff000080" } } }]
            }
        };
        var before = DocumentSerializer.Serialize(source);
        var plan = MatrixSheet.Plan([new(9, 6, "Logo" + string.Concat(Enumerable.Repeat("🟠", 240)))],
            [new(SheetSize.Native), new(SheetSize.Native, Background: "#fff"), new(SheetSize.Native, Background: "#000"),
                new(SheetSize.Native, Background: "checker", Zoom: 3), new(SheetSize.Native, Background: "checker", Zoom: 3)],
            new(Gap: 5, Labels: labels, Background: sheet));
        using var session = Open();
        byte[] Draw() => SkiaContactSheetRenderer.RenderMatrix(plan, _ => source, session, false, false, default).Png;
        var bytes = Draw();
        Assert.Equal(bytes, Draw());
        using var image = SKBitmap.Decode(bytes);
        var background = SKColor.Parse(sheet);
        Assert.Equal(background, image.GetPixel(0, 0));
        foreach (var cell in plan.Cells)
        {
            var box = cell.Cell;
            Assert.Equal(background, image.GetPixel(box.Right, box.Y));
            if (labels)
            {
                for (var offset = 0; offset < 128; offset += 64)
                    Assert.Contains(Enumerable.Range(0, 64 * 20), i =>
                        image.GetPixel(box.X + offset + i % 64, box.Bottom + i / 64) != background);
            }
            for (var y = 0; y < box.Height; y++)
                for (var x = 0; x < box.Width; x++)
                {
                    var insideX = x - (box.Width - 9 * cell.Zoom) / 2;
                    var insideY = y - (box.Height - 6 * cell.Zoom) / 2;
                    var inside = insideX >= 0 && insideX < 9 * cell.Zoom && insideY >= 0 && insideY < 6 * cell.Zoom;
                    var ground = cell.Condition switch
                    {
                        0 => inside ? SKColors.Blue : background,
                        1 => SKColors.White,
                        2 => SKColors.Black,
                        _ => (x / 12 + y / 12) % 2 == 0 ? SKColors.White : new SKColor(212, 212, 216)
                    };
                    var expected = inside && insideX < 8 * cell.Zoom
                        ? new SKColor((byte)(128 + ground.Red / 2), (byte)(ground.Green / 2), (byte)(ground.Blue / 2))
                        : ground;
                    Assert.Equal(expected, image.GetPixel(box.X + x, box.Y + y));
                }
        }
        Assert.Equal(before, DocumentSerializer.Serialize(source));
    }

    [Fact]
    public void IsolatedNodeRetainsTokenAndLeavesHolesOnSheetColour()
    {
        var rect = new RectangleNode
        {
            Width = 2,
            Height = 3,
            Transform = new Transform { X = 10, Y = 6 },
            Style = new Style { Fill = new Fill { TokenRef = "{ink}" } }
        };
        var group = new GroupNode
        {
            Children = [rect, new RectangleNode { Width = 1, Height = 1, Transform = new Transform { X = 16, Y = 6 }, Order = "a1" }]
        };
        var source = new Document
        {
            Id = Guid.NewGuid(),
            Canvas = new Canvas { Width = 32, Height = 32, Background = "#00ff00" },
            Root = new FrameNode { Width = 32, Height = 32, Children = [group] }
        };
        new DocumentEngine().SetColorToken(source, "ink", "#0f172a");
        var before = DocumentSerializer.Serialize(source);
        var builder = new TransientDocumentBuilder((_, _, _, _) => new(new BoundingBox(10, 6, 7, 3), []));
        var cropped = builder.Build(source, group.Id, TransientCrop.Ink).Document;
        var plan = MatrixSheet.Plan([new(7, 3, "piece")], [new(SheetSize.Native)], new(Gap: 0, Background: "#fedcba"));
        using var session = Open();
        var result = SkiaContactSheetRenderer.RenderMatrix(plan, _ => cropped, session, false, true, default);
        using var image = SKBitmap.Decode(result.Png);
        Assert.Equal(new SKColor(15, 23, 42), image.GetPixel(1, 2));
        Assert.Equal(new SKColor(254, 220, 186), image.GetPixel(4, 2));
        Assert.Equal(before, DocumentSerializer.Serialize(source));
    }

    [Fact]
    public void ValidationFailureCancellationAndRendererFailureNeverYieldPartialSheets()
    {
        var source = new Document { Canvas = new Canvas { Width = 1, Height = 1 } };
        var before = DocumentSerializer.Serialize(source);
        using var session = new Probe();
        MatrixResult Draw(SheetCondition last, CancellationToken ct = default)
        {
            var plan = MatrixSheet.Plan([new(1, 1, "x")], [new(SheetSize.Native), last], new());
            return SkiaContactSheetRenderer.RenderMatrix(plan, _ => source, session, false, false, ct);
        }
        SheetCondition valid = new(SheetSize.Native);
        Assert.Equal(EngineErrors.InvalidDimensions, Assert.Throws<DocumentEngineException>(() => Draw(new(SheetSize.Edge, 1001))).Code);
        Assert.Throws<OperationCanceledException>(() => Draw(valid, new CancellationToken(true)));
        Assert.Equal(0, session.Calls);
        using var cts = new CancellationTokenSource();
        session.Next = () => { cts.Cancel(); return Probe.Pixel; };
        Assert.Equal(cts.Token, Assert.Throws<OperationCanceledException>(() => Draw(valid, cts.Token)).CancellationToken);
        Assert.Equal(1, session.Calls);
        foreach (var bad in new Func<RenderResult>[] {
            () => Probe.Pixel with { Width = 2, Data = new byte[8] },
            () => Probe.Pixel with { Data = [] },
            () => Probe.Pixel with { MimeType = "image/png" },
            () => throw new InvalidOperationException("renderer")
        })
        {
            var initial = session.Calls;
            session.Next = () => session.Calls == initial + 1 ? Probe.Pixel : bad();
            Assert.Equal("RENDER_FAILED", Assert.Throws<DocumentEngineException>(() => Draw(valid)).Code);
            Assert.Equal(initial + 2, session.Calls);
        }
        Assert.False(session.Disposed);
        Assert.Equal(before, DocumentSerializer.Serialize(source));
    }

    private sealed class Probe : IRenderSession
    {
        public static RenderResult Pixel => new() { Data = new byte[4], Width = 1, Height = 1, MimeType = RgbaImage.MimeType };
        public Func<RenderResult> Next { get; set; } = () => Pixel;
        public int Calls { get; private set; }
        public bool Disposed { get; private set; }
        public RenderResult Render(Document document, RenderOptions options, CancellationToken cancellationToken)
        {
            Assert.Equal(RenderFormat.Rgba8, options.Format);
            Assert.Empty(options.FontDirectories);
            Calls++;
            return Next();
        }
        public void Dispose() => Disposed = true;
    }
}
