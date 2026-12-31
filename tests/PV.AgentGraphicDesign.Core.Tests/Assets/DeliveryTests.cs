using System.Security.Cryptography;
using System.Text.Json;
using PV.AgentGraphicDesign.Core.Authoring;
using PV.AgentGraphicDesign.Core.Compiler;
using PV.AgentGraphicDesign.Core.Motion;
using PV.AgentGraphicDesign.Core.Rendering;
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
    public void ValidateEvenUnusedInputAndRefuseEscapeLinkCancellationAndDuplicates()
    {
        var recipe = Recipe(""" "outputs":{"mark":{"layers":[{"input":"back"}],"widths":[16]}} """);
        Assert.Throws<DocumentEngineException>(() => Run(recipe.Replace("front.png", "back.png")));
        Assert.Throws<DocumentEngineException>(() => Run(recipe.Replace("front.png", "../front.png")));
        Assert.Throws<JsonException>(() => Run(recipe.Replace("\"version\":1", "\"version\":1,\"version\":1")));
        Assert.Throws<OperationCanceledException>(() => Run(recipe, ct: new(true)));
        if (OperatingSystem.IsLinux())
        {
            File.CreateSymbolicLink(At("link.png"), At("front.png"));
            Assert.Throws<DocumentEngineException>(() => Run(recipe.Replace("front.png", "link.png")));
        }
        Assert.False(Directory.Exists(At("out")));
    }

    public void Dispose()
    {
        _fonts.Dispose();
        Directory.Delete(_root, true);
    }
}
