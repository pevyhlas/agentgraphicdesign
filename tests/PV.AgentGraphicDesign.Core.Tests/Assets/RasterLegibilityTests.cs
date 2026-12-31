using System.Security.Cryptography;
using System.Text.Json;
using PV.AgentGraphicDesign.Core.Compiler;
using PV.AgentGraphicDesign.Core.Motion;
using PV.AgentGraphicDesign.Core.Rendering;
using PV.AgentGraphicDesign.Skia;
using Xunit;

namespace PV.AgentGraphicDesign.Core.Tests.Assets;

public sealed class RasterLegibilityTests
{
    private static RgbaImage Mask(params string[] rows)
    {
        var bytes = rows.SelectMany(row => row.SelectMany(c => new byte[] { 0, 0, 0, (byte)c })).ToArray();
        return new(rows[0].Length, rows.Length, bytes);
    }

    [Fact]
    public void DiagonalsConnectInkButNotEnclosedBackgroundAndHalfAlphaAffectsContrast()
    {
        var mask = Mask("\0ÿ\0", "ÿ\0ÿ", "\0\u0080\0");
        var m = RasterLegibility.Measure(mask, ["#ffffff", "#000000"], default);
        Assert.Equal(4, m.ForegroundPixels);
        Assert.Equal(1, m.Islands);
        Assert.Equal(1, m.Holes);
        Assert.Equal(8, m.SinglePixelRuns);
        Assert.Equal(2, m.SinglePixelGaps);
        Assert.Equal(0, m.Grounds[0].BelowThree);
        Assert.InRange(m.Grounds[0].MinimumRatio!.Value, 3.9, 4.1);
        Assert.Equal(4, m.Grounds[1].BelowThree);
        Assert.Equal(1, m.Grounds[1].MinimumRatio);
        var solid = RasterLegibility.Measure(Mask("ÿÿ\0", "ÿÿ\0"), ["#ffffff"], default);
        Assert.Equal(0, solid.SinglePixelRuns);
        Assert.Equal(0, solid.SinglePixelGaps);
        Assert.Equal(21, solid.Grounds[0].MinimumRatio);
        Assert.Equal("empty-mask", RasterLegibility.Measure(Mask("\u007f"), ["#ffffff"], default).Unavailable);
    }

    [Fact]
    public void BoundedAtFourMegapixelsEvenWhenHighlyFragmented()
    {
        var pixels = new byte[2048 * 2048 * 4];
        Array.Fill(pixels, (byte)255);
        var image = new RgbaImage(2048, 2048, pixels);
        var solid = RasterLegibility.Measure(image, ["#ffffff"], default);
        Assert.Equal("full-mask", solid.Unavailable);
        Assert.Null(solid.Grounds[0].BelowThree);
        for (int i = 0; i < 2048 * 2048; i++)
            if ((i + i / 2048) % 2 == 0) pixels[i * 4 + 3] = 0;
        var fragmented = RasterLegibility.Measure(image, ["#ffffff"], default);
        Assert.Equal(1, fragmented.Islands);
        Assert.Equal(2046 * 2046 / 2, fragmented.Holes);
        Assert.Throws<OperationCanceledException>(() => RasterLegibility.Measure(image, ["#ffffff"], new(true)));
        Assert.Throws<DocumentEngineException>(() => RasterLegibility.Measure(
            new(2049, 2048, new byte[2049 * 2048 * 4]), ["#ffffff"], default));
    }

    [Fact]
    public void GalleryUsesFinalPngWidthsAndEscapesTitleAndRemainsAdvisory()
    {
        var root = Directory.CreateTempSubdirectory("agd-review-");
        try
        {
            using var fonts = new SkiaTextMeasurer(new FontPolicy { SystemFonts = false });
            var service = new DesignService(fonts, new SkiaRenderer());
            string At(string name) => Path.Combine(root.FullName, name);
            var pixels = new byte[36];
            Array.Fill(pixels, (byte)255, 12, 4);
            Array.Fill(pixels, (byte)255, 20, 4);
            var data = PaintEngine.Png(3, 3, pixels, default);
            File.WriteAllBytes(At("mark.png"), data);
            var recipe = """
                {"version":1,"inputs":{"mark":{"file":"mark.png","sha256":"PIN"}},
                "gallery":"<script>alert(1)</script>&",
                "outputs":{"card":{"layers":[{"input":"mark"}],"canvas":[3,3],"widths":[3,1],"densities":[2,1],"analyze":["#fff"]}}}
                """.Replace("PIN", Convert.ToHexStringLower(SHA256.HashData(data)));
            var source = At("ui.delivery.json");
            File.WriteAllText(source, recipe);
            var check = service.Run(new("check", source)).Report;
            Assert.False(check.Saved);
            Assert.Equal(check.Revision, service.Run(new("export", source, Output: At("out"))).Report.Revision);
            var html = File.ReadAllText(At("out/index.html"));
            Assert.DoesNotContain("<script>", html);
            Assert.Contains("&lt;script&gt;", html);
            Assert.Contains("default-src 'none'", html);
            var rows = JsonSerializer.Deserialize<JsonElement>(File.ReadAllBytes(At("out/index.json"))).GetProperty("cases");
            var reviews = rows.EnumerateArray().Where(row => row.TryGetProperty("algorithm", out _)).ToArray();
            Assert.Equal(4, reviews.Length);
            Assert.All(reviews, r => Assert.Equal("card-6.png", r.GetProperty("reference").GetString()));
            Assert.Contains("possible-loss-or-merge", reviews[0].GetRawText());
            Assert.Contains("low-contrast", reviews[^1].GetRawText());
            Assert.Contains(Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(At("out/index.html")))), rows.GetRawText());
            foreach (var bad in new[] { recipe.Replace("#fff", "#fff0"), recipe.Replace("#fff", "#fff\",\"#ffffff"),
                recipe.Replace("[3,1]", "[2048,2047,2046]").Replace("[2,1]", "[1]"),
                recipe.Replace("\"analyze\"", "\"format\":\"jpeg\",\"quality\":80,\"analyze\"") })
            {
                File.WriteAllText(source, bad);
                Assert.Throws<DocumentEngineException>(() => service.Run(new("export", source, Output: At("bad"))));
                Assert.False(Directory.Exists(At("bad")));
            }
        }
        finally { root.Delete(true); }
    }
}
