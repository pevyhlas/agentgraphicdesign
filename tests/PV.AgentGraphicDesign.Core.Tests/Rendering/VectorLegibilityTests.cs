using System.Security.Cryptography;
using System.Text.Json;
using PV.AgentGraphicDesign.Core.Documents;
using PV.AgentGraphicDesign.Core.Documents.Nodes;
using PV.AgentGraphicDesign.Core.Rendering;
using PV.AgentGraphicDesign.Core.Serialization;
using PV.AgentGraphicDesign.Core.Tests.Schema;
using PV.AgentGraphicDesign.Skia;
using SkiaSharp;
using Xunit;
using Xunit.Abstractions;

namespace PV.AgentGraphicDesign.Core.Tests.Rendering;

public sealed class VectorLegibilityTests(ITestOutputHelper log) : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("agd-legibility-").FullName;
    private readonly Document _doc = new DocumentEngine().CreateDocument("mark", 8, 8);
    public void Dispose() => Directory.Delete(_root, true);

    private static Style Ink(string colour) => new() { Fill = new Fill { Color = colour } };
    private static RectangleNode Bar(int x, int w, string colour = "#000000", string order = "a0") =>
        new() { Width = w, Height = 2, Transform = new() { X = x, Y = 2 }, Style = Ink(colour), Order = order };

    private string[] Inventory() => Directory.EnumerateFileSystemEntries(_root, "*", SearchOption.AllDirectories)
        .Order(StringComparer.Ordinal).Select(p => p + (File.Exists(p) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))) : "/")).ToArray();

    private async Task<LegibilityReport> Check(LegibilityRequest request, Guid? id = null, IRenderer? renderer = null,
        long operations = AnalysisWork.MaxOperations, CancellationToken ct = default)
    {
        var path = Path.Combine(_root, "input");
        File.WriteAllText(path, DocumentSerializer.Serialize(_doc));
        var before = Inventory();
        int copies = 0, reads = 0;
        var reader = new ReferenceReader(true, ReferenceReader.MaxInputBytes, p => { reads++; return File.OpenRead(p); });
        var service = new VectorLegibility(renderer ?? new SkiaRenderer(), reader, () => copies++);
        try
        {
            var report = await service.AnalyzeAsync(new("input", id), request, _root, ct, operations);
            Assert.Equal((1, 1), (reads, copies));
            Assert.Equal("input", report.Document);
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))), report.DocumentSha256);
            Assert.DoesNotContain(_root, JsonSerializer.Serialize(report));
            return report;
        }
        finally { Assert.Equal(before, Inventory()); }
    }

    [Theory]
    [InlineData("#000000", 0, "#aaaaaa", 2.706929, "failed")]
    [InlineData("#000000", 0.5, "#ffffff", 6.288530, "passed")]
    [InlineData("#ffffff", 0, "#ffffff", 6.288530, "passed")]
    [InlineData("#ffffff", 0.5, "#ffffff", 6.288530, "passed")]
    public async Task PlacementCanReverseContrast(string narrow, double dx, string colour, double ratio, string outcome)
    {
        _doc.Root.Children.Add(new GroupNode
        {
            Transform = new() { X = dx },
            Children = [Bar(1, 2, "#ffffff"), Bar(5, 1, narrow, "a1")]
        });
        var report = await Check(new([8], ["#606060"]));
        Assert.True(report.PlacementSensitive);
        Assert.Equal(outcome, report.Outcome);
        var ground = Assert.Single(Assert.Single(report.Steps).Measurements!.Grounds);
        Assert.Equal((colour, ratio), (ground.Colour, ground.Ratio));
    }

    [Theory]
    [InlineData("#949494", 3.033470, "passed")]
    [InlineData("#959595", 2.995346, "failed")]
    public async Task BadgeMarginAtStablePeak(string colour, double expected, string status)
    {
        var badge = new EllipseNode { Width = 6, Height = 6, Style = Ink(colour) };
        _doc.Root.Children.Add(badge);
        foreach (var shift in new[] { 0, 0.25, 0.5 })
        {
            badge.Transform = new() { X = 1 + shift, Y = 1 };
            var image = RgbaImage.FromRender(new SkiaRenderer().Render(_doc, new() { Format = RenderFormat.Rgba8, SystemFonts = false }));
            var edge = Enumerable.Range(0, 64).Select(k => image.Pixel(k % 8, k / 8)).First(p => p.A is > 0 and < 192);
            var centre = image.Pixel(4, 4);
            Assert.Equal(255, centre.A);
            var report = await Check(new([8], ["#fff"]));
            var ground = Assert.Single(report.Steps[0].Measurements!.Grounds);
            log.WriteLine($"shift={shift} edge={edge} centre={centre} colour={ground.Colour} margin={ground.Ratio - 3:F6}");
            Assert.Equal(expected, ground.Ratio);
            Assert.Equal(status, report.Outcome);
        }
    }

    [Fact]
    public async Task AuthoredPaintOrderWinsOverSelectionAndChildArrayOrder()
    {
        var front = Bar(2, 4, "#ffffff", "a1");
        var back = Bar(0, 4);
        _doc.Root.Children.AddRange([front, back]);
        var request = new LegibilityRequest([8, 8], ["#000"], [front.Id, back.Id], MinContrast: 1, MinPairContrast: 21);
        var renderer = new AnalysisObserver();
        var report = await Check(request, renderer: renderer);
        Assert.Equal((1, 6), (renderer.Sessions, renderer.Draws));
        Assert.Equal("agd-legibility/1", report.Algorithm);
        Assert.Equal(new[] { "contrast", "coverage" }, report.Checks);
        Assert.Equal(new[] { back.Id, front.Id }, report.RegionIds);
        var first = report.Steps[0].Measurements!;
        Assert.Equal(new[] { 4d, 8d }, first.Regions.Select(r => r.Coverage));
        Assert.Equal(21, Assert.Single(first.Pairs).Ratio);
        Assert.Equal("passed", report.Outcome);
        Assert.Equal(JsonSerializer.Serialize(first), JsonSerializer.Serialize(report.Steps[1].Measurements));
        Assert.Equal(JsonSerializer.Serialize(report), JsonSerializer.Serialize(await Check(request)));
        Assert.Throws<ObjectDisposedException>(() => renderer.Session!.Render(_doc, new()));
    }

    [Fact]
    public async Task UnselectedIdenticalPaintExcludesGroundCheckAndHiddenPaintDoesNot()
    {
        var underneath = Bar(1, 2);
        var selected = Bar(1, 2, order: "a1");
        _doc.Root.Children.AddRange([underneath, selected]);
        var request = new LegibilityRequest([8], ["#000"], [selected.Id]);
        var renderer = new AnalysisObserver();
        var report = await Check(request, renderer: renderer);
        Assert.Equal(3, renderer.Draws);
        var overlap = report.Steps[0].Measurements!;
        Assert.Equal("overlap", Assert.Single(overlap.Regions).ColourBasis);
        Assert.Equal(1, Assert.Single(overlap.Grounds).Ratio);
        Assert.Empty(overlap.Findings);
        underneath.Visible = false;
        Assert.Equal("failed", (await Check(request)).Outcome);
    }

    [Fact]
    public async Task CropsUseAuthoredRootsAndPreserveTokensAndOpacity()
    {
        new DocumentEngine().SetColorToken(_doc, "ink", "#000000");
        var leaf = Bar(1, 2);
        leaf.Style = new Style { Fill = new Fill { TokenRef = "{ink}" } };
        var group = new GroupNode { Children = [leaf], Style = new Style { Opacity = 0.5 } };
        _doc.Root.Children.Add(group);
        var request = new LegibilityRequest([2], ["#fff"]);
        var grouped = await Check(request, group.Id);
        Assert.Equal(leaf.Id, Assert.Single(grouped.RegionIds));
        Assert.Equal("#7f7f7f", Assert.Single(grouped.Steps[0].Measurements!.Grounds).Colour);
        Assert.Equal("unsupported", (await Check(request, leaf.Id)).Outcome);
        var isolated = await Check(request with { Regions = [leaf.Id] }, leaf.Id);
        Assert.Equal(4, Assert.Single(isolated.Steps[0].Measurements!.Regions).Coverage);
        Assert.Equal(21, Assert.Single(isolated.Steps[0].Measurements!.Grounds).Ratio);
        await Assert.ThrowsAsync<DocumentEngineException>(() => Check(request with { Regions = [group.Id] }, leaf.Id));
        await Assert.ThrowsAsync<DocumentEngineException>(() => Check(request with { Regions = [group.Id, leaf.Id] }));
        leaf.Visible = false;
        var hidden = await Check(request with { Regions = [leaf.Id] });
        Assert.Equal("unsupported", hidden.Outcome);
        Assert.Equal(0, Assert.Single(hidden.Steps[0].Measurements!.Regions).Coverage);
    }

    [Fact]
    public async Task SourceBackgroundNeverEntersSafeZone()
    {
        _doc.Canvas.Background = "#000000";
        _doc.Root.Children.Add(Bar(3, 2));
        var request = new LegibilityRequest([8], ["#fff"], SafeZone: true);
        var report = await Check(request);
        Assert.Equal(new[] { "contrast", "coverage", "safeZone" }, report.Checks);
        Assert.Equal(0, report.Steps[0].Measurements!.OutsideSafeZone);
        _doc.Canvas.Width = 7;
        await Assert.ThrowsAsync<DocumentEngineException>(() => Check(request));
    }

    [Fact]
    public async Task PrefixAndPrecedenceAtExactWorkBoundary()
    {
        _doc.Root.Children.Add(Bar(0, 2));
        var request = new LegibilityRequest([8, 4], ["#000"]);
        // Two nodes, artwork + mask: initial 4, first 18 + 64*6 + 3, second 18 + 16*6 + 3.
        var failed = await Check(request, operations: 409);
        Assert.Equal("failed", failed.Outcome);
        Assert.Equal("incomplete", failed.Steps[1].Status);
        Assert.Null(failed.Steps[1].Measurements);
        var incomplete = await Check(request, operations: 408);
        Assert.Equal("incomplete", incomplete.Outcome);
        Assert.All(incomplete.Steps, step => Assert.Null(step.Measurements));
        Assert.Equal("passed", (await Check(request with { MinContrast = 1 }, operations: 526)).Outcome);
        _doc.Root.Children[0].Visible = false;
        var hidden = await Check(request with { Regions = [_doc.Root.Children[0].Id] }, operations: 409);
        Assert.Equal("unsupported", hidden.Steps[0].Status);
        Assert.Equal("incomplete", hidden.Outcome);
    }

    [Fact]
    public async Task InvalidRequestsRefuseBeforeReadingOrRendering()
    {
        var ok = new LegibilityRequest([1, 2, 3, 4, 5, 6, 7, 1024], ["#fff", "#000", "#123", "#456"],
            Enumerable.Range(0, 32).Select(_ => Guid.NewGuid()).ToArray(), 1024, 1, 21);
        Assert.Equal(32, LegibilitySettings.Validate(ok).Regions!.Length);
        var service = new VectorLegibility(new AnalysisObserver());
        foreach (var bad in new[]
        {
            ok with { Sizes = [] }, ok with { Sizes = [0] }, ok with { Sizes = [1025] },
            ok with { Sizes = [.. ok.Sizes, 1] }, ok with { Backgrounds = [] },
            ok with { Backgrounds = [.. ok.Backgrounds!, "#abc"] }, ok with { Backgrounds = ["checker"] },
            ok with { Backgrounds = ["#fff0"] }, ok with { Regions = [.. ok.Regions!, Guid.NewGuid()] },
            ok with { Regions = [Guid.Empty, Guid.Empty] }, ok with { ReferenceSize = 1025 },
            ok with { ReferenceSize = 63, Sizes = [1] }, ok with { ReferenceSize = 512 },
            ok with { MinContrast = double.NaN }, ok with { MinPairContrast = 21.1 }, ok with { MinContrast = 0 }
        })
        {
            var ex = await Assert.ThrowsAsync<DocumentEngineException>(() => service.AnalyzeAsync(new("absent"), bad, _root));
            Assert.Contains(ex.Code, new[] { EngineErrors.ResourceLimit, EngineErrors.InvalidArguments, EngineErrors.InvalidProperty });
        }
    }

    [Fact]
    public async Task TooManyAutoRegionsAndOutputPixelsRefuseBeforeDraw()
    {
        var renderer = new AnalysisObserver();
        for (var i = 0; i < 33; i++) _doc.Root.Children.Add(Bar(0, 1, order: $"a0{i:D2}1"));
        var request = new LegibilityRequest([8]);
        Assert.Equal(EngineErrors.ResourceLimit, (await Assert.ThrowsAsync<DocumentEngineException>(() => Check(request, renderer: renderer))).Code);
        _doc.Root.Children.RemoveRange(12, 21);
        var over = new LegibilityRequest([1024, 1020, 1002, 969, 944], ReferenceSize: 1024);
        Assert.Equal(EngineErrors.ResourceLimit, (await Assert.ThrowsAsync<DocumentEngineException>(() => Check(over, renderer: renderer))).Code);
        Assert.Equal(0, renderer.Draws);
        Assert.Throws<ObjectDisposedException>(() => renderer.Session!.Render(_doc, new()));
    }

    [Fact]
    public async Task CancellationDisposesAndDoesNotTouchInputs()
    {
        using var cts = new CancellationTokenSource();
        _doc.Root.Children.Add(Bar(0, 2));
        var renderer = new AnalysisObserver { OnDraw = cts.Cancel };
        var ex = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Check(new([8]), renderer: renderer, ct: cts.Token));
        Assert.Equal(cts.Token, ex.CancellationToken);
        Assert.Throws<ObjectDisposedException>(() => renderer.Session!.Render(_doc, new()));
    }

    [Fact]
    public async Task MissingAndIncompleteImagesCannotUsePlaceholderPixels()
    {
        var valid = AnalysisObserver.Png(16);
        var image = new ImageNode { Width = 8, Height = 8 };
        _doc.Root.Children.Add(image);
        var request = new LegibilityRequest([8, 4], ["#fff"], SafeZone: true);
        foreach (var src in new[] { "missing.png", "data:image/png;base64,AA==", valid[..^40] })
        {
            image.Src = src;
            var legacy = new SkiaRenderer().Render(_doc, new() { SystemFonts = false }).Data;
            var report = await Check(request);
            Assert.Equal(image.Id, report.UnavailableImage);
            Assert.Equal("unsupported", report.Outcome);
            Assert.All(report.Steps, s => Assert.Null(s.Measurements));
            Assert.Equal(legacy, new SkiaRenderer().Render(_doc, new() { SystemFonts = false }).Data);
        }
        image.Visible = false;
        Assert.Null((await Check(request)).UnavailableImage);
        image.Visible = true;
        image.Src = valid;
        var measured = await Check(request);
        Assert.Null(measured.UnavailableImage);
        Assert.Equal(64, Assert.Single(measured.Steps[0].Measurements!.Regions).Coverage);
        Assert.Equal("failed", measured.Outcome);
    }

    [Fact]
    public async Task TextAnchorsUseInspectedFacesAtWeight400AndChargeCrop()
    {
        var fonts = Path.Combine(JsonSchemaContractTests.FindRepositoryRoot(), "tests", "Fixtures", "fonts");
        var font = Path.Combine(fonts, "NotoSans-Regular.ttf");
        Assert.Equal("b85c38ecea8a7cfb39c24e395a4007474fa5a4fc864f6ee33309eb4948d232d5",
            Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(font))));
        var text = new TextNode { Text = "A A", FontSize = 24, FontWeight = 400, MaxWidth = 250, Style = Ink("#000") };
        _doc.Root.Children.Add(text);
        var request = new LegibilityRequest([64], ["#fff"], [text.Id], StrictFonts: true, FontDirectories: [fonts]);
        var areas = new List<double>();
        foreach (var family in new[] { "Inter", "Noto Sans" })
        {
            text.FontFamily = family;
            var observer = new AnalysisObserver();
            var report = await Check(request, text.Id, observer);
            Assert.Empty(report.Diagnostics);
            Assert.Equal((1, 2, 2), (observer.Sessions, observer.Loads, observer.Draws));
            // Per probe/render: wrap candidate "A A" and final "A A".
            Assert.Equal(3 * 2 * (64 + 3), observer.Work!.TextUnits);
            var area = Assert.Single(report.Steps[0].Measurements!.Regions).Coverage;
            Assert.True(area > 0);
            areas.Add(area);
            log.WriteLine($"{family} 400: area {area:F6}");
        }
        Assert.NotEqual(areas[0], areas[1]);
        text.FontFamily = "Unavailable fixture";
        var fallback = await Check(request with { StrictFonts = false, Sizes = [32, 32] }, text.Id);
        Assert.Single(fallback.Diagnostics, d => d.Code == RenderDiagnosticCodes.FontSubstituted);
    }
}

internal sealed class AnalysisObserver : IRenderer
{
    internal int Draws, Loads, Sessions;
    internal Action? OnDraw { get; init; }
    internal SkiaRenderSession? Session { get; private set; }
    internal AnalysisWork? Work { get; private set; }
    internal List<SKImage> Decodes { get; } = [];
    public RenderResult Render(Document document, RenderOptions options) => throw new InvalidOperationException();
    public IRenderSession OpenSession(InspectedFontSet fonts, CancellationToken cancellationToken)
    {
        Sessions++;
        return Session = new SkiaRenderSession(fonts, cancellationToken, path =>
        {
            var face = SKTypeface.FromFile(path);
            Assert.NotNull(face);
            Loads++;
            return face;
        }, () => { Draws++; OnDraw?.Invoke(); })
        {
            OnAnalysisRender = work => Work = work,
            OnAnalysisImage = image =>
            {
                if (Decodes.Count != 0) Assert.Equal(IntPtr.Zero, Decodes[^1].Handle);
                Decodes.Add(image);
            }
        };
    }

    internal static string Png(int side)
    {
        using var bitmap = new SKBitmap(side, side);
        bitmap.Erase(SKColors.Black);
        using var encoded = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return "data:image/png;base64," + Convert.ToBase64String(encoded.AsSpan());
    }
}
