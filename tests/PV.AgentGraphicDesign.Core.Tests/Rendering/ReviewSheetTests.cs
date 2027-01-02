using System.Text.Json;
using PV.AgentGraphicDesign.Core.Documents;
using PV.AgentGraphicDesign.Core.Documents.Nodes;
using PV.AgentGraphicDesign.Core.Persistence;
using PV.AgentGraphicDesign.Core.Rendering;
using PV.AgentGraphicDesign.Core.Serialization;
using PV.AgentGraphicDesign.Core.Tests.Schema;
using PV.AgentGraphicDesign.Skia;
using SkiaSharp;
using Xunit;

namespace PV.AgentGraphicDesign.Core.Tests.Rendering;

public sealed class ReviewSheetTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("agd-review-").FullName;
    private readonly Document _doc = new DocumentEngine().CreateDocument("sample", 64, 64);
    private readonly Guid _node = Guid.NewGuid();

    public ReviewSheetTests()
    {
        new DocumentEngine().SetColorToken(_doc, "ink", "#0f172a");
        _doc.Root.Children.Add(new RectangleNode
        {
            Id = _node,
            Width = 12,
            Height = 8,
            Order = "a0",
            Style = new Style { Fill = new Fill { TokenRef = "{ink}" } }
        });
        File.WriteAllText(Path.Combine(_root, "input"), DocumentSerializer.Serialize(_doc));
    }

    public void Dispose() => Directory.Delete(_root, true);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InvalidGradientOutsideCropRefusesBeforeMeasurement(bool parent)
    {
        var source = Path.Combine(_root, "input");
        var raw = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllBytesAsync(source))!;
        var frame = raw["root"]!;
        var children = frame["children"]!.AsArray();
        var sibling = children[0]!.DeepClone();
        sibling["id"] = Guid.NewGuid();
        sibling["order"] = "a1";
        children.Add(sibling);
        var other = parent ? frame : sibling;
        other["style"] = System.Text.Json.Nodes.JsonNode.Parse("""
            {"fill":{"gradient":{"type":"radial","stops":[{"offset":0,"color":"#000000"},null]}}}
            """);
        var malformed = raw.ToJsonString();
        await File.WriteAllTextAsync(source, malformed);
        var renderer = new TrackingRenderer();
        var copies = 0;
        var service = new ReviewSheets(renderer, onCopy: () => copies++);
        var error = await Assert.ThrowsAsync<DocumentEngineException>(() => service.RenderAsync(
            [new("input", _node)], new(), [new(SheetSize.Native)], false, _root, null, default));
        Assert.Equal(EngineErrors.ParseError, error.Code);
        Assert.Equal((0, 0, 0), (renderer.Sessions, renderer.Renders, copies));
        Assert.Equal(malformed, await File.ReadAllTextAsync(source));
        Assert.Equal(source, Assert.Single(Directory.EnumerateFileSystemEntries(_root)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RepeatedNodeChecksFamilyLimitBeforeOpeningSession(bool token)
    {
        var input = Path.Combine(_root, "input");
        var output = Path.Combine(_root, "prior.png");
        var refs = new AssetReference[] { new("input", _node), new("./input", _node) };
        var family = new string('M', DocumentLimits.MaxFontFamilyLength);
        _doc.Root.Children.Clear();
        _doc.Root.Children.Add(new TextNode
        {
            Id = _node,
            Text = "A",
            FontSize = 24,
            FontFamily = token ? null : family,
            TypographyTokenRef = token ? "{face}" : null
        });
        if (token)
            _doc.Tokens = new DesignTokens { Typography = new() { ["face"] = new() { FontFamily = family } } };
        var valid = DocumentSerializer.Serialize(_doc);
        await File.WriteAllTextAsync(input, valid);
        var renderer = new TrackingRenderer();
        var result = await new ReviewSheets(renderer).RenderAsync(refs, new() { SystemFonts = false },
            [new(SheetSize.Native)], false, _root, output, default);
        Assert.Equal((1, 2), (renderer.Sessions, renderer.Renders));
        await File.WriteAllBytesAsync(output, result.Png);

        var oversized = valid.Replace(family, family + "M", StringComparison.Ordinal);
        await File.WriteAllTextAsync(input, oversized);
        var refused = new TrackingRenderer();
        var error = await Assert.ThrowsAsync<DocumentEngineException>(() => new ReviewSheets(refused)
            .RenderAsync(refs, new() { SystemFonts = false }, [new(SheetSize.Native)], false, _root, output, default));
        Assert.Equal(EngineErrors.ResourceLimit, error.Code);
        Assert.DoesNotContain(family, error.Message);
        Assert.Equal((0, 0), (refused.Sessions, refused.Renders));
        Assert.Equal(oversized, await File.ReadAllTextAsync(input));
        Assert.Equal(result.Png, await File.ReadAllBytesAsync(output));
    }

    [Theory]
    [InlineData(false, 64)]
    [InlineData(true, 100.12345)]
    public async Task RawFractionalGeometryMatchesDirectRendering(bool matrix, double width)
    {
        // Avoid the persistence writer: it quantizes these source values to four places.
        var raw = JsonSerializer.SerializeToUtf8Bytes(new
        {
            version = 1,
            id = _doc.Id,
            name = "raw",
            revn = 1,
            canvas = new { width, height = 64 },
            root = new
            {
                type = "frame",
                id = _doc.Root.Id,
                width,
                height = 64,
                children = new[] { new {
                    type = "rectangle", id = _node, width = 100000, height = 64,
                    transform = new { scaleX = 0.00004 }, style = new { fill = new { color = "#ff0000" } }
                } }
            }
        });
        var path = Path.Combine(_root, "input");
        await File.WriteAllBytesAsync(path, raw);
        var renderer = new SkiaRenderer();
        var direct = renderer.Render(DocumentSerializer.Deserialize(raw)!,
            new RenderOptions { Format = RenderFormat.Png, Background = "#ffffff" });
        var sheet = await new ReviewSheets(renderer).RenderAsync([new("input")],
            new() { Gap = 0, CellSize = 64, Background = "#ffffff" },
            matrix ? [new(SheetSize.Native)] : null, false, _root, null, default);
        if (matrix)
            Assert.Equal(width, sheet.Report["refs"]![0]!["width"]!.GetValue<double>());
        using var expected = SKBitmap.Decode(direct.Data);
        using var actual = SKBitmap.Decode(sheet.Png);
        Assert.Equal(256, actual.Pixels.Count(pixel => pixel == SKColors.Red));
        Assert.Equal(expected.Pixels, actual.Pixels);
        Assert.Equal(raw, await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public void MapCapCountsTheSerializedBytesIncludingEscapes()
    {
        // Two quotes, one escaped newline and the remaining ASCII bytes.
        var text = "\n" + new string('a', ReviewSheets.MaxReportBytes - 4);
        Assert.Equal(text, ReviewSheets.BoundedNode(text).GetValue<string>());
        Assert.Equal("OUTPUT_TOO_LARGE",
            Assert.Throws<DocumentEngineException>(() => ReviewSheets.BoundedNode(text + "a")).Code);
    }

    [Fact]
    public void CancellationAfterStagingPreservesExistingOutputAndCleansUp()
    {
        var path = Path.Combine(_root, "sheet.png");
        File.WriteAllText(path, "prior");
        using var cts = new CancellationTokenSource();
        var error = Assert.Throws<OperationCanceledException>(() => AtomicDocumentFile.WriteAtomic(path, stream =>
        {
            stream.Write("replacement"u8);
            cts.Cancel();
        }, true, cts.Token));
        Assert.Equal(cts.Token, error.CancellationToken);
        Assert.Equal("prior", File.ReadAllText(path));
        Assert.Equal(2, Directory.EnumerateFileSystemEntries(_root).Count());
    }

    [Fact]
    public async Task DirectoryNotesStayOrderedAcrossTransposedCells()
    {
        var dir = Directory.CreateDirectory(Path.Combine(_root, "fonts")).FullName;
        foreach (var name in new[] { "z.ttf", "a.ttf" })
            File.WriteAllText(Path.Combine(dir, name), "invalid");
        var result = await new ReviewSheets(new SkiaRenderer()).RenderAsync(
            [new("input", _node), new("input"), new("input", _node)],
            new() { FontDirectories = [dir] }, [new(SheetSize.Native), new(SheetSize.Edge, 16)], true, _root, null, default);
        Assert.DoesNotContain(_root, result.Report.ToJsonString());
        var cells = result.Report["cells"]!.AsArray();
        Assert.Equal(6, cells.Count);
        for (var i = 0; i < cells.Count; i++)
        {
            var cell = cells[i]!;
            Assert.Equal(i / 2, cell["reference"]!.GetValue<int>());
            Assert.Equal(i % 2, cell["condition"]!.GetValue<int>());
            var notes = cell["diagnostics"]!.AsArray();
            Assert.Equal(2, notes.Count);
            Assert.Contains("a.ttf", notes[0]!["message"]!.GetValue<string>());
            Assert.Contains("z.ttf", notes[1]!["message"]!.GetValue<string>());
        }
    }

    [Fact]
    public async Task MaximumGridAndMatrixCountsRenderAtSmallSizes()
    {
        var service = new ReviewSheets(new SkiaRenderer());
        var grid = await service.RenderAsync(Enumerable.Repeat(new AssetReference("input"), 256).ToArray(),
            new() { CellSize = 8, Gap = 0 }, null, false, _root, null, default);
        Assert.Equal(256, grid.Report["cells"]!.AsArray().Count);
        var matrix = await service.RenderAsync(Enumerable.Repeat(new AssetReference("input"), 64).ToArray(),
            new() { Gap = 0 }, Enumerable.Repeat(new SheetCondition(SheetSize.Edge, 8), 4).ToArray(),
            false, _root, null, default);
        Assert.Equal(256, matrix.Report["cells"]!.AsArray().Count);
        Assert.Equal(512, matrix.Report["height"]!.GetValue<int>());
    }

    [Theory]
    [InlineData(64, 2, 2, 4)]
    [InlineData(8, 8, 4, 32)]
    [InlineData(65, 1, 1, 0)]
    [InlineData(9, 8, 4, 0)]
    [InlineData(1, 11, 3, 0)]
    [InlineData(1, 32, 32, 0)]
    [InlineData(1, 33, 1, 0)]
    public void CheckProductBeforeConstructingPairs(int refs, int sizes, int grounds, int expected)
    {
        int pairs = 0;
        SheetCondition[]? Expand() => SheetConditions.Expand(refs, null,
            Enumerable.Repeat(JsonElement.Parse("16"), sizes).ToArray(), new string?[grounds], null, () => pairs++);
        if (expected == 0)
            Assert.Equal(EngineErrors.ResourceLimit, Assert.Throws<DocumentEngineException>(() => Expand()).Code);
        else
            Assert.Equal(expected, Expand()!.Length);
        Assert.Equal(expected, pairs);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RepeatedNonAdjacentViewsShareCaptureFontLoadAndCopy(bool matrix)
    {
        var renderer = new TrackingRenderer();
        int opens = 0, copies = 0;
        var reader = new ReferenceReader(false, ReferenceReader.MaxInputBytes, p =>
        {
            opens++;
            return File.OpenRead(p);
        });
        var service = new ReviewSheets(renderer, reader, () => copies++);
        var args = new AssetReference[] { new("input", _node, "one"), new("input"), new("./input", _node, "three") };
        var result = await service.RenderAsync(args, new() { Labels = true, FontDirectories = [BoldDirectory()] },
            matrix ? [new(SheetSize.Native), new(SheetSize.Edge, 16)] : null, matrix, _root, null, default);
        Assert.Equal((1, 2, 1, 1), (opens, copies, renderer.Sessions, renderer.Loads));
        Assert.Equal(matrix ? 6 : 3, renderer.Renders);
        Assert.Throws<ObjectDisposedException>(() => renderer.Session!.Render(_doc, new RenderOptions()));
        var cells = result.Report["cells"]!.AsArray();
        Assert.Equal(matrix ? 6 : 3, cells.Count);
        var ordered = matrix ? result.Report["refs"]!.AsArray() : cells;
        Assert.Equal(new[] { "one", "sample", "three" }, ordered.Select(r => r!["label"]!.GetValue<string>()));
        if (matrix)
        {
            Assert.Equal(12, cells[0]!["renderWidth"]!.GetValue<int>());
            Assert.Equal(64, cells[2]!["renderWidth"]!.GetValue<int>());
            Assert.Equal(2, cells[4]!["column"]!.GetValue<int>());
            using var png = SKBitmap.Decode(result.Png);
            foreach (int i in new[] { 0, 4 })
            {
                var image = cells[i]!["image"]!;
                Assert.Equal(new SKColor(15, 23, 42), png.GetPixel(image["x"]!.GetValue<int>() + 1, image["y"]!.GetValue<int>() + 1));
            }
        }
    }

    [Fact]
    public async Task InlineLimitPrecedesCopyAndRenderAndSessionIsDisposedOnRefusalAndCancellation()
    {
        int copies = 0;
        using var cts = new CancellationTokenSource();
        var renderer = new TrackingRenderer();
        var service = new ReviewSheets(renderer, onCopy: () =>
        {
            if (++copies == 2) cts.Cancel();
        });
        Task<SheetOutput> Run(int gap) => service.RenderAsync([new("input", _node)], new() { Gap = gap },
            [new(SheetSize.Edge, 2047)], false, _root, null, cts.Token);
        Assert.Equal(EngineErrors.InvalidDimensions, (await Assert.ThrowsAsync<DocumentEngineException>(() => Run(1))).Code);
        Assert.Equal(0, copies);
        Assert.Equal(0, renderer.Renders);
        Assert.Throws<ObjectDisposedException>(() => renderer.Session!.Render(_doc, new RenderOptions()));
        var limit = await service.RenderAsync([new("input", _node)], new() { Gap = 0 },
            [new(SheetSize.Edge, 2048)], false, _root, null, default);
        Assert.Equal(2048, limit.Report["width"]!.GetValue<int>());
        Assert.Equal(1, renderer.Renders);
        var cancelled = await Assert.ThrowsAsync<OperationCanceledException>(() => Run(0));
        Assert.Equal(cts.Token, cancelled.CancellationToken);
        Assert.Throws<ObjectDisposedException>(() => renderer.Session!.Render(_doc, new RenderOptions()));
        Assert.Equal(2, copies);
        Assert.Equal(1, renderer.Renders);
        Assert.Single(Directory.EnumerateFileSystemEntries(_root));
    }

    [Theory]
    [InlineData("#ffffff")]
    [InlineData("#000000")]
    public async Task CaptionsChangeOnlyTheirOwnBandHalf(string ground)
    {
        async Task<SKBitmap> Draw(string caption, string condition)
        {
            var result = await new ReviewSheets(new SkiaRenderer()).RenderAsync([new("input", Label: caption)],
                new() { Gap = 3, Labels = true, Background = ground, SystemFonts = false },
                [new(SheetSize.Edge, 16, "checker", 3, condition)], false, _root, null, default);
            return SKBitmap.Decode(result.Png);
        }
        using var baseline = await Draw("Noon", "Light");
        Assert.Equal((134, 74), (baseline.Width, baseline.Height));
        foreach (var left in new[] { true, false })
        {
            using var changed = left ? await Draw("Ember", "Light") : await Draw("Noon", "Dark");
            var changes = 0;
            for (int y = 0; y < 74; y++)
                for (int x = 0; x < 134; x++)
                    if (changed.GetPixel(x, y) != baseline.GetPixel(x, y))
                    {
                        Assert.True(y >= 51 && y < 71 && x >= 3 && x < 131 && (x < 67) == left);
                        changes++;
                    }
            Assert.True(changes > 0);
        }
    }

    [Fact]
    public async Task DirectoryFontChangesTextButNeitherMatrixCaption()
    {
        _doc.Root.Children.Clear();
        _doc.Root.Children.Add(new TextNode { Id = Guid.NewGuid(), Text = "Aa", FontFamily = "Inter", FontWeight = 400, FontSize = 32 });
        File.WriteAllText(Path.Combine(_root, "input"), DocumentSerializer.Serialize(_doc));
        async Task<SKBitmap> Draw(string[] directories)
        {
            var result = await new ReviewSheets(new SkiaRenderer()).RenderAsync([new("input")],
                new() { Gap = 0, Labels = true, SystemFonts = false, StrictFonts = true, FontDirectories = directories },
                [new(SheetSize.Native, Label: "Control")], false, _root, null, default);
            return SKBitmap.Decode(result.Png);
        }
        using var regular = await Draw([]);
        using var bold = await Draw([BoldDirectory()]);
        var changes = 0;
        for (int y = 0; y < 84; y++)
            for (int x = 0; x < 128; x++)
                if (regular.GetPixel(x, y) != bold.GetPixel(x, y))
                {
                    Assert.True(y < 64);
                    changes++;
                }
        Assert.True(changes > 0);
    }

    private string BoldDirectory()
    {
        var dir = Directory.CreateDirectory(Path.Combine(_root, "fonts")).FullName;
        File.Copy(Path.Combine(JsonSchemaContractTests.FindRepositoryRoot(), "src", "PV.AgentGraphicDesign.Skia",
            "Fonts", "Inter-Bold.ttf"), Path.Combine(dir, "bold.ttf"));
        return dir;
    }

    private sealed class TrackingRenderer : IRenderer
    {
        public int Loads { get; private set; }
        public int Renders { get; private set; }
        public int Sessions { get; private set; }
        public SkiaRenderSession? Session { get; private set; }
        public RenderResult Render(Document document, RenderOptions options) => throw new InvalidOperationException();
        public IRenderSession OpenSession(InspectedFontSet fonts, CancellationToken cancellationToken)
        {
            Sessions++;
            return Session = new SkiaRenderSession(fonts, cancellationToken, path =>
            {
                Loads++;
                return SKTypeface.FromFile(path);
            }, () => Renders++);
        }
    }
}
