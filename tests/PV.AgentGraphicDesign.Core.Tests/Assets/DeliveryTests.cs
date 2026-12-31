using System.Security.Cryptography;
using System.Text.Json;
using PV.AgentGraphicDesign.Core.Assets;
using PV.AgentGraphicDesign.Core.Authoring;
using PV.AgentGraphicDesign.Core.Compiler;
using PV.AgentGraphicDesign.Core.Motion;
using PV.AgentGraphicDesign.Core.Rendering;
using PV.AgentGraphicDesign.Core.Tests.Rendering;
using PV.AgentGraphicDesign.Skia;
using Xunit;

namespace PV.AgentGraphicDesign.Core.Tests.Assets;

public sealed class DeliveryTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("agd-delivery-").FullName;
    private readonly SkiaTextMeasurer _fonts = new(new FontPolicy { SystemFonts = false });
    private string At(string name) => Path.Combine(_root, name);
    private string Pin(string name, params byte[] pixels)
    {
        var png = PaintEngine.Png(pixels.Length / 4, 1, pixels, default);
        File.WriteAllBytes(At(name + ".png"), png);
        return Convert.ToHexStringLower(SHA256.HashData(png));
    }

    private DesignReport Run(string body, string? output = "out", CancellationToken ct = default)
    {
        File.WriteAllText(At("ui.delivery.json"), body);
        return new DesignService(_fonts, new SkiaRenderer()).Run(new(output == null ? "check" : "export",
            At("ui.delivery.json"), Output: output == null ? null : At(output)), ct).Report;
    }

    private string Recipe(string extra)
    {
        var back = Pin("back", 0, 0, 255, 255);
        var front = Pin("front", 0, 0, 0, 0, 255, 0, 0, 128, 0, 0, 0, 0);
        return $$$"""
            {"version":1,"inputs":{"back":{"file":"back.png","sha256":"{{{back}}}"},
            "front":{"file":"front.png","sha256":"{{{front}}}"}},{{{extra}}}}
            """;
    }

    [Fact]
    public void TrimCompositeDensityAndMatrixAreStable()
    {
        var recipe = Recipe("""
            "outputs":{"badge":{"layers":[{"input":"back"},{"input":"front","trim":true,"rect":[1,1,2,2]}],
            "canvas":[4,4],"widths":[4,8],"densities":[1,2]}},
            "board":{"rows":["back","front"],"columns":[{"key":"small","size":3,"background":"#ffffff","zoom":3}]}
            """);
        var check = Run(recipe, null);
        Assert.False(check.Saved);
        Assert.Equal(check.Revision, Run(recipe).Revision);
        Assert.Equal(check.Revision, Run(recipe, "again").Revision);
        Assert.Throws<DocumentEngineException>(() => Run(recipe));
        Assert.Equal(4, check.Counts["files"]);
        var image = RuntimeReview.DecodeCapture(File.ReadAllBytes(At("out/badge-4.png")));
        Assert.Equal(new RgbaPixel(0, 0, 255, 255), image.Pixel(0, 0));
        Assert.Equal(new RgbaPixel(128, 0, 127, 255), image.Pixel(1, 1));
        var index = JsonSerializer.Deserialize<JsonElement>(File.ReadAllBytes(At("out/index.json")));
        var rows = index.GetProperty("cases");
        Assert.Equal("badge-4.png 4w, badge-8.png 8w, badge-16.png 16w", rows[2].GetProperty("srcset").GetString());
        Assert.Contains("badge-8.png\") 2x", rows[0].GetProperty("imageSet").GetString());
        var box = rows[3].GetProperty("cells")[1].GetProperty("image");
        int x = box.GetProperty("x").GetInt32(), y = box.GetProperty("y").GetInt32();
        var board = RuntimeReview.DecodeCapture(File.ReadAllBytes(At("out/board.png")));
        Assert.Equal(new RgbaPixel(255, 255, 255, 255), board.Pixel(x + 2, y));
        for (int i = 3; i < 6; i++)
            for (int j = 0; j < 3; j++)
                Assert.Equal(new RgbaPixel(255, 127, 127, 255), board.Pixel(x + i, y + j));
    }

    [Fact]
    public void BudgetIsReservedBeforePixelDecodeAndAggregateSampling()
    {
        Pin("pixel", 1, 2, 3, 255);
        var data = File.ReadAllBytes(At("pixel.png"));
        Assert.Equal(1, RuntimeReview.Decode(data, default, false, 1).Width);
        Assert.Equal(EngineErrors.ResourceLimit,
            Assert.Throws<DocumentEngineException>(() => RuntimeReview.Decode(data, default, false, 0)).Code);
        var recipe = Recipe("""
            "outputs":{"large":{"layers":[{"input":"back"}],"widths":[4093,4094,4095,4096],"canvas":[4096,2048]},
            "small":{"layers":[{"input":"back"}],"widths":[256]}}
            """);
        Assert.Equal(EngineErrors.ResourceLimit, Assert.Throws<DocumentEngineException>(() => Run(recipe)).Code);
        Assert.False(Directory.Exists(At("out")));
    }

    [Fact]
    public void FractionalCompositeBelowThreeAppearsInBothIndexAndGallery()
    {
        var pin = Pin("ink", 0, 0, 0, 137, 0, 0, 0, 0);
        var recipe = $$$"""
            {"version":1,"inputs":{"ink":{"file":"ink.png","sha256":"{{{pin}}}"}},"gallery":"Contrast",
            "outputs":{"card":{"layers":[{"input":"ink"}],"widths":[2],"analyze":["#f116bf"]}}
            }
            """;
        Assert.True(Run(recipe).Saved);
        var index = JsonSerializer.Deserialize<JsonElement>(File.ReadAllBytes(At("out/index.json")));
        var row = Assert.Single(index.GetProperty("cases").EnumerateArray(), c => c.TryGetProperty("algorithm", out _));
        var ground = row.GetProperty("metrics").GetProperty("grounds")[0];
        Assert.Equal(2.999995, ground.GetProperty("minimumRatio").GetDouble());
        Assert.Equal(1, ground.GetProperty("belowThree").GetInt32());
        Assert.Contains("low-contrast", row.GetProperty("advisories").EnumerateArray().Select(c => c.GetString()));
        Assert.Contains("low contrast", File.ReadAllText(At("out/index.html")));
    }

    [Fact]
    public void AnalyzedRenditionsShareTheInputDecodeBudget()
    {
        var png = PaintEngine.Png(1024, 1024, new byte[1024 * 1024 * 4], default);
        File.WriteAllBytes(At("blank.png"), png);
        var pin = new { file = "blank.png", sha256 = Convert.ToHexStringLower(SHA256.HashData(png)) };
        var inputs = Enumerable.Range(0, 31).ToDictionary(n => "image" + n, _ => pin);
        string RecipeWithWidths(params int[] widths) => JsonSerializer.Serialize(new
        {
            version = 1,
            inputs,
            outputs = new { card = new { layers = new[] { new { input = "image0" } }, widths, analyze = new[] { "#fff" } } }
        });
        Assert.True(Run(RecipeWithWidths(1024)).Saved);
        Assert.Equal(EngineErrors.ResourceLimit, Assert.Throws<DocumentEngineException>(
            () => Run(RecipeWithWidths(1, 1024), "excess")).Code);
        Assert.False(Directory.Exists(At("excess")));
    }

    [Fact]
    public void HalfPixelEdgesAndHeightsRoundToEven()
    {
        var recipe = Recipe("""
            "outputs":{"edge":{"layers":[{"input":"back","fit":"cover","rect":[0,0,90,90]}],"canvas":[100,90],"widths":[35]},
            "half":{"layers":[{"input":"back"}],"canvas":[14,7],"widths":[29,115]}}
            """);
        Assert.True(Run(recipe).Saved);
        RgbaImage Image(string file) => RuntimeReview.DecodeCapture(File.ReadAllBytes(At("out/" + file + ".png")));
        var edge = Image("edge-35");
        Assert.Equal(32, edge.Height);
        Assert.Equal(255, edge.Alpha(31, 31));
        Assert.Equal(0, edge.Alpha(32, 31));
        Assert.Equal(14, Image("half-29").Height);
        Assert.Equal(58, Image("half-115").Height);
    }

    [Fact]
    public void CancellationDuringStagingLeavesNothingPublished()
    {
        using var cancel = new CancellationTokenSource();
        string Resolve(string path)
        {
            if (Path.GetFileName(path) == "index.json" && Path.GetFileName(Path.GetDirectoryName(path))!.StartsWith(".agd-", StringComparison.Ordinal))
                cancel.Cancel();
            return path;
        }
        var recipe = Recipe(""" "outputs":{"a":{"layers":[{"input":"back"}],"widths":[16]}} """);
        File.WriteAllText(At("ui.delivery.json"), recipe);
        var service = new DesignService(_fonts, new SkiaRenderer(), Resolve);
        Assert.Throws<OperationCanceledException>(() => service.Run(new("export", At("ui.delivery.json"), Output: At("out")), cancel.Token));
        Assert.Empty(Directory.GetDirectories(_root));
    }

    [Fact]
    public void FocusClipsAndCircleUsesOnlyTheInsetArea()
    {
        var recipe = Recipe("""
            "outputs":{
              "left":{"layers":[{"input":"front","fit":"cover","focus":[0,0]}],"canvas":[1,1],"widths":[1]},
              "center":{"layers":[{"input":"front","fit":"cover"}],"canvas":[1,1],"widths":[1]},
              "disc":{"layers":[{"input":"back","fit":"circle","padding":1}],"canvas":[6,6],"widths":[6]}}
            """);
        Assert.True(Run(recipe).Saved);
        RgbaImage Image(string file) => RuntimeReview.DecodeCapture(File.ReadAllBytes(At("out/" + file + ".png")));
        Assert.Equal(0, Image("left-1").Alpha(0, 0));
        Assert.Equal(128, Image("center-1").Alpha(0, 0));
        var disc = Image("disc-6");
        Assert.Equal(0, disc.Alpha(0, 2));
        Assert.Equal(255, disc.Alpha(1, 2));
        Assert.Equal(255, disc.Alpha(4, 2));
        Assert.Equal(0, disc.Alpha(5, 2));
    }

    [Theory]
    [InlineData("jpeg")]
    [InlineData("webp")]
    public void LossyQualityReachesEncoder(string format)
    {
        var recipe = Recipe("""
            "outputs":{"card":{"layers":[{"input":"front"}],"background":"#00ff00",
              "format":"FORMAT","quality":5,"widths":[90]}}
            """.Replace("FORMAT", format));
        Assert.True(Run(recipe).Saved);
        Assert.True(Run(recipe.Replace("quality\":5", "quality\":98"), "high").Saved);
        var file = "/card-90." + format;
        Assert.NotEqual(File.ReadAllBytes(At("out" + file)), File.ReadAllBytes(At("high" + file)));
    }

    [Fact]
    public void OriginalComparisonSeesHiddenRgbAndBlocksPublication()
    {
        // Independent straight RGBA fixtures: red 9 vs 8, alpha zero.
        // The native compositor would canonicalize both to transparent black.
        string Hidden(string key, string png)
        {
            var data = Convert.FromBase64String(png);
            File.WriteAllBytes(At(key + ".png"), data);
            return Convert.ToHexStringLower(SHA256.HashData(data));
        }
        var a = Hidden("a", "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGPgZGBgAAAAKQAKuJp7QQAAAABJRU5ErkJggg==");
        var b = Hidden("b", "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGPgYGBgAAAAJQAJdWWCkwAAAABJRU5ErkJggg==");
        var recipe = $$$"""
            {"version":1,"inputs":{"a":{"file":"a.png","sha256":"{{{a}}}"},"b":{"file":"b.png","sha256":"{{{b}}}"}},
            "comparisons":{"phone.light":{"reference":"a","actual":"b","tolerance":0}} }
            """;
        Assert.Equal("phone.light", Assert.Single(Run(recipe).Findings).Target);
        Assert.False(Directory.Exists(At("out")));
        Assert.True(Run(recipe.Replace("tolerance\":0", "tolerance\":1")).Saved);
    }

    [Theory]
    [InlineData("\"outputs\":{\"a\":{\"layers\":[{\"input\":\"front\"}],\"format\":\"jpeg\",\"quality\":80,\"widths\":[3]}}")]
    [InlineData("\"outputs\":{\"a\":{\"layers\":[{\"input\":\"front\"}],\"widths\":[8192],\"canvas\":[1,1]}}")]
    [InlineData("\"outputs\":{\"a\":{\"layers\":[{\"input\":\"front\",\"padding\":2147483647}],\"widths\":[2]}}")]
    [InlineData("\"outputs\":{\"a\":{\"layers\":[{\"input\":\"front\",\"fit\":\"circle\"}],\"widths\":[32]}}")]
    [InlineData("\"outputs\":{\"a\":{\"layers\":[{\"input\":\"front\"}],\"widths\":[32]},\"A\":{\"layers\":[{\"input\":\"back\"}],\"widths\":[32]}}")]
    [InlineData("\"board\":{\"rows\":[\"back\"],\"columns\":[{\"key\":\"x\",\"size\":2048,\"zoom\":16}]}")]
    [InlineData("\"board\":{\"rows\":[\"Back\"],\"columns\":[{\"key\":\"x\",\"size\":3}]}")]
    public void InvalidBeforePublication(string extra)
    {
        Assert.Throws<DocumentEngineException>(() => Run(Recipe(extra)));
        Assert.False(Directory.Exists(At("out")));
    }

    [Fact]
    public void ValidateEvenUnusedInputAndRefuseEscapeCancellationAndDuplicates()
    {
        var recipe = Recipe(""" "outputs":{"mark":{"layers":[{"input":"back"}],"widths":[16]}} """);
        Assert.Throws<DocumentEngineException>(() => Run(recipe.Replace("front.png", "back.png")));
        Assert.Throws<DocumentEngineException>(() => Run(recipe.Replace("front.png", "../front.png")));
        Assert.Throws<JsonException>(() => Run(recipe.Replace("\"version\":1", "\"version\":1,\"version\":1")));
        Assert.Throws<OperationCanceledException>(() => Run(recipe, ct: new(true)));
        Assert.False(Directory.Exists(At("out")));
    }

    [UnixInspectionFact]
    public void RejectLinkedPlateEvenWithMatchingHash()
    {
        var recipe = Recipe(""" "outputs":{"mark":{"layers":[{"input":"back"}],"widths":[16]}} """);
        File.CreateSymbolicLink(At("link.png"), At("front.png"));
        Assert.Throws<DocumentEngineException>(() => Run(recipe.Replace("front.png", "link.png")));
        Assert.False(Directory.Exists(At("out")));
    }

    [Fact]
    public async Task LargeManifestCountsRepeatedSourcesAndSpriteMembersBeforeLoading()
    {
        var assets = Enumerable.Range(0, 512).Select(i => new { source = "icon.json", output = $"generated/{i}.svg" }).ToArray();
        var engine = new DocumentEngine(renderer: new SkiaRenderer());
        var pipeline = new AssetPipeline(engine, new VectorAssetProducer(engine));
        var manifest = At("assets.json");
        File.WriteAllText(manifest, JsonSerializer.Serialize(new
        {
            version = 1,
            outputRoot = "generated",
            assets,
            sprites = new[] { new { sources = new[] { "missing.json" }, output = "generated/sprite.svg" } }
        }));
        Assert.Equal(EngineErrors.ResourceLimit,
            (await Assert.ThrowsAsync<DocumentEngineException>(() => pipeline.RunAsync(manifest, false))).Code);
        Assert.False(Directory.Exists(At("generated")));
        var document = engine.CreateDocument("icon", 24, 24);
        engine.AddNode(document, null, new() { Type = "rectangle", Name = "ink", Width = 24, Height = 24, Fill = "#000000" });
        File.WriteAllText(At("icon.json"), engine.ToJson(document));
        File.WriteAllText(manifest, JsonSerializer.Serialize(new { version = 1, outputRoot = "generated", assets }));
        var result = await pipeline.RunAsync(manifest, false);
        Assert.Equal(512, result.Files.Count);
        Assert.True(result.Success);
        Assert.True((await pipeline.RunAsync(manifest, true)).Success);
    }

    public void Dispose()
    {
        _fonts.Dispose();
        Directory.Delete(_root, true);
    }
}
