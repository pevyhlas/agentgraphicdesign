using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using PV.AgentGraphicDesign.Core.Compiler;
using PV.AgentGraphicDesign.Core.Motion;
using PV.AgentGraphicDesign.Core.Rendering;
using PV.AgentGraphicDesign.Skia;
using Xunit;

namespace PV.AgentGraphicDesign.Core.Tests.Assets;

public sealed class MatrixTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("agd-matrix-").FullName;
    private readonly SkiaTextMeasurer _fonts = new(new FontPolicy { SystemFonts = false });
    private readonly JsonNode _input = JsonSerializer.SerializeToNode(DesignCatalog.Topic("matrix"))!["matrix"]!;
    private const string Key = "cue.p32.night.idle";
    private string At(string name) => Path.Combine(_root, name);
    private static string Sha(byte[] value) => Convert.ToHexStringLower(SHA256.HashData(value));
    private JsonNode Subject => _input["subjects"]!["cue"]!;
    private JsonNode Pin(string side) => _input[side]![Key]!;

    public MatrixTests()
    {
        foreach (var side in new[] { "before", "after" }) Directory.CreateDirectory(At(side));
        Draw("reference", 0);
        Draw("actual", 0);
    }

    private void Draw(string side, byte color, int size = 32, bool opaque = false)
    {
        var pixels = new byte[size * size * 4];
        if (opaque) Array.Fill(pixels, (byte)255);
        for (int i = 0; i < 4; i++) pixels[4 * (10 * size + 8) + i] = i == 3 ? (byte)255 : color;
        var bytes = PaintEngine.Png(size, size, pixels, default);
        File.WriteAllBytes(At(_input[side + "Root"] + "/cue.png"), bytes);
        Pin(side)["sha256"] = Sha(bytes);
    }

    private DesignReport Run(string? output = null, CancellationToken ct = default, string? text = null)
    {
        var source = At("ui.matrix.json");
        File.WriteAllText(source, text ?? _input.ToJsonString());
        return new DesignService(_fonts, new SkiaRenderer()).Run(new("matrix", source,
            Output: output == null ? null : At(output)), ct).Report;
    }

    private JsonNode Index(string output) => JsonNode.Parse(File.ReadAllBytes(At(output + "/index.json")))!;

    [Fact]
    public void MatchingPixelsCanHavePersistentWarningsAndDeclaredStyleFailures()
    {
        var report = Run("first");
        Assert.Equal("pass", report.Verdict);
        var index = Index("first");
        var row = index["cases"]![0]!;
        Assert.Contains("persistent:low-contrast:#181818", row["reading"]!["advisories"]!.ToString());
        Assert.Equal(100, row["reading"]!["contrast"]![0]!["actualPercent"]!.GetValue<double>());
        Assert.True(File.Exists(At("first/" + row["weak"])));
        Assert.Null(row["difference"]);
        Assert.Equal(report.Revision, Sha(File.ReadAllBytes(At("first/index.json"))));
        foreach (var (name, pin) in index["files"]!.AsObject())
            Assert.Equal(pin!.GetValue<string>(), Sha(File.ReadAllBytes(At("first/" + name))));
        Assert.Equal(report.Revision, Run("second").Revision);
        Assert.Throws<DocumentEngineException>(() => Run("first"));
        Subject["rules"] = JsonNode.Parse("""{"font":"Inter","fontSize":14,"weight":400,"gap":4,"color":"#fff"}""");
        Assert.Equal("incomplete", Run().Verdict);
        Pin("actual")["style"] = JsonNode.Parse("""{"font":"Inter","fontSize":14,"weight":500,"gap":3,"color":"#FFFFFF"}""");
        Assert.Equal("fail", Run("style").Verdict);
        var styles = Index("style")["cases"]![0]!["styles"]!.AsArray();
        Assert.Equal(["gap", "weight"], styles.Where(s => s!["result"]!.ToString() == "different")
            .Select(s => s!["field"]!.ToString()));
    }

    [Fact]
    public void CropDifferenceAndReadabilityUseIndependentRegions()
    {
        Subject["sizes"]!["p32"]!["region"] = JsonNode.Parse("""{"x":8,"y":9,"width":3,"height":3}""");
        Subject["source"] = "</p><script>1</script>";
        Draw("actual", 255);
        var report = Run("changed");
        Assert.Equal("fail", report.Verdict);
        Assert.Equal([Key], report.Changed);
        var row = Index("changed")["cases"]![0]!;
        Assert.Equal(1, row["delta"]!["changedPixels"]!.GetValue<int>());
        Assert.Contains("new:low-contrast:#ffffff", row["reading"]!["advisories"]!.ToString());
        Assert.Contains("resolved:low-contrast:#181818", row["reading"]!["advisories"]!.ToString());
        Assert.DoesNotContain("<script>", File.ReadAllText(At("changed/index.html")));
        Assert.All(new[] { "difference", "weak", "detail" }, k => Assert.True(File.Exists(At("changed/" + row[k]))));
        Draw("actual", 255, opaque: true);
        Run("opaque");
        Assert.Equal("full-mask", Index("opaque")["cases"]![0]!["reading"]!["actual"]!["unavailable"]!.ToString());
        Subject["sizes"]!["p32"]!["region"] = JsonNode.Parse("""{"x":0,"y":0,"width":1,"height":1}""");
        Assert.Equal("fail", Run("outside").Verdict);
        Assert.Equal("empty-mask", Index("outside")["cases"]![0]!["reading"]!["reference"]!["unavailable"]!.ToString());
    }

    [Fact]
    public void IndependentAxesNeverZipOrResize()
    {
        Subject["themes"] = new JsonArray("night", "Night");
        Subject["states"] = new JsonArray("idle", "pressed");
        var report = Run("missing");
        Assert.Equal((4, 1, "incomplete"), (report.Total, report.Checked, report.Verdict));
        Assert.Equal(3, report.Counts["missing"]);
        Assert.Equal(Key, Index("missing")["cases"]![3]!["target"]!.ToString());
        Draw("actual", 0, 31);
        Assert.Equal(1, Run().Counts["dimensions"]);
        File.Delete(At("after/cue.png"));
        Assert.Equal(4, Run().Counts["missing"]);
        Assert.Throws<OperationCanceledException>(() => Run("cancel", new(true)));
        Assert.False(Directory.Exists(At("cancel")));
    }

    [Fact]
    public void AutomaticBatchLimitAndAnalysisBudget()
    {
        void States(int count) => Subject["states"] = JsonSerializer.SerializeToNode(
            Enumerable.Range(1, count).Select(i => i == 1 ? "idle" : $"s{i}").ToArray());
        States(128);
        Assert.Equal(4, Run().Counts["batches"]);
        States(129);
        Assert.Throws<DocumentEngineException>(() => Run("large"));
        States(2);
        Subject["sizes"]!["p32"] = JsonNode.Parse("""{"width":2048,"height":2048}""");
        Assert.Throws<DocumentEngineException>(() => Run("large"));
        Assert.False(Directory.Exists(At("large")));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("dimensions")]
    public void ConfirmedStyleViolationSurvivesIncompleteImageEvidence(string status)
    {
        if (status == "missing") _input["reference"]!.AsObject().Clear();
        else Draw("reference", 0, 31);
        Pin("actual")["style"]!["gap"] = 3;
        var report = Run("mixed");
        Assert.Equal("fail", report.Verdict);
        Assert.Equal(1, report.Counts[status]);
        Assert.Contains(report.Findings, f => f.Rule == "matrix." + status && f.Incomplete);
        Assert.Contains(report.Findings, f => f.Rule == "matrix.style.gap" && !f.Incomplete && f.Actual == "3");
        var index = Index("mixed");
        Assert.Equal("fail", index["verdict"]!.ToString());
        Assert.Equal(2, index["findings"]!.AsArray().Count);
        Assert.Contains("style", index["cases"]![0]!["next"]!.ToString());
    }

    [Theory]
    [InlineData("x")]
    [InlineData("y")]
    [InlineData("width")]
    [InlineData("height")]
    public void ExplicitRegionRequiresEveryField(string field)
    {
        var region = JsonNode.Parse("""{"x":0,"y":0,"width":32,"height":32}""")!.AsObject();
        Subject["sizes"]!["p32"]!["region"] = region;
        Assert.Equal("pass", Run().Verdict);
        region.Remove(field);
        Assert.Throws<JsonException>(() => Run("bad"));
        Assert.False(Directory.Exists(At("bad")));
    }

    [Fact]
    public void OrientationTaggedFilesKeepOriginalLinksAndUnrotatedPanels()
    {
        // A 3 by 2 image with a red pixel at the top left and EXIF orientation 6.
        var raw = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAMAAAACCAYAAACddGYaAAAAGmVYSWZNTQAqAAAACAABARIAAwAAAAEABgAAAAAAANZnS2kAAAAQSURBVHicY/jPwPCfARsAAC7rAf+nvHtlAAAAAElFTkSuQmCC");
        var stripped = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAMAAAACCAYAAACddGYaAAAAEElEQVR4nGP4z8DwnwEbAAAu6wH/p7x7ZQAAAABJRU5ErkJggg==");
        Subject["sizes"]!["p32"] = JsonNode.Parse("""{"width":3,"height":2}""");
        File.WriteAllBytes(At("after/cue.png"), raw);
        File.WriteAllBytes(At("before/cue.png"), stripped);
        Pin("actual")["sha256"] = Sha(raw);
        Pin("reference")["sha256"] = Sha(stripped);
        Assert.Equal("pass", Run("oriented").Verdict);
        var current = Index("oriented")["cases"]![0]!["actual"]!;
        Assert.Equal(raw, File.ReadAllBytes(At("oriented/" + current["file"])));
        Assert.Equal(stripped, File.ReadAllBytes(At("oriented/" + current["panel"])));
        var html = File.ReadAllText(At("oriented/index.html"));
        Assert.Contains($"src=\"{current["panel"]}\"", html);
        Assert.Contains($"href=\"{current["file"]}\"", html);
    }

    [Theory]
    [InlineData("after", "../after")]
    [InlineData("cue.png", "/cue.png")]
    [InlineData("cue.png", "sub/../cue.png")]
    [InlineData("cue.p32.night.idle", "cue.p32.night.Hover")]
    [InlineData("\"idle\"", "\"idle\",\"idle\"")]
    [InlineData("\"gap\":4", "\"gap\":-1")]
    [InlineData("\"height\":32", "\"height\":0")]
    [InlineData("#ffffff", "#181818")]
    public void RejectsInvalidBindings(string from, string to)
    {
        var text = _input.ToJsonString();
        Assert.Contains(from, text);
        Assert.Throws<DocumentEngineException>(() => Run("bad", text: text.Replace(from, to)));
        Assert.False(Directory.Exists(At("bad")));
    }

    [Fact]
    public void StrictPinsAndRefusalLeaveNoGallery()
    {
        Assert.Throws<JsonException>(() => Run("bad", text: _input.ToJsonString().Replace("\"version\":1", "\"version\":1,\"version\":1")));
        Assert.Throws<DocumentEngineException>(() => Run("bad", text: _input.ToJsonString().PadRight(262145)));
        File.WriteAllText(At("after/cue.png"), "wrong");
        Assert.Throws<DocumentEngineException>(() => Run("bad"));
        Pin("actual")["sha256"] = Sha("wrong"u8.ToArray());
        Assert.Throws<DocumentEngineException>(() => Run("bad"));
        File.Delete(At("after/cue.png"));
        File.CreateSymbolicLink(At("after/cue.png"), At("before/cue.png"));
        Assert.Throws<DocumentEngineException>(() => Run("bad"));
        Assert.False(Directory.Exists(At("bad")));
    }

    public void Dispose()
    {
        _fonts.Dispose();
        Directory.Delete(_root, true);
    }
}
