using System.Security.Cryptography;
using System.Text.Json;
using PV.AgentGraphicDesign.Core.Assets;
using PV.AgentGraphicDesign.Core.Authoring;
using PV.AgentGraphicDesign.Core.Compiler;
using PV.AgentGraphicDesign.Core.Documents.Nodes;
using PV.AgentGraphicDesign.Core.Motion;
using PV.AgentGraphicDesign.Core.Rendering;
using PV.AgentGraphicDesign.Core.Tests.Rendering;
using PV.AgentGraphicDesign.Skia;
using Xunit;

namespace PV.AgentGraphicDesign.Core.Tests.Assets;

public sealed class WorkflowTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("agd-selection-").FullName;
    private readonly SkiaTextMeasurer _fonts = new(new FontPolicy { SystemFonts = false });
    private readonly SkiaRenderer _renderer = new();
    private string At(string path) => Path.Combine(_root, path);
    private void Write(string file, string value) => File.WriteAllText(At(file), value);
    private const string Workflow = """
        {"version":1,"manifest":"assets.json","baseline":"installed",
        "routes":{"ui.png":"out/a.png","ui.svg":"out/b.svg","other.png":"out/c.png","indirect.png":"other.png"},
        "groups":{"icons":["ui.svg","ui.png"]},"recipes":{"icon.json":"signal"}}
        """;
    private const string Manifest = """
        {"version":1,"outputRoot":"out","assets":[{"source":"icon.json","output":"out/a.png"},
        {"source":"absent.json","output":"out/c.png"}],"sprites":[{"sources":["second.json","icon.json"],"output":"out/b.svg"}]}
        """;

    private DesignReport Run(string action, string? target = null, string? output = null, string? pin = null,
        string source = "kit.workflow.json", CancellationToken ct = default) =>
        new DesignService(_fonts, _renderer).Run(new(action, At(source), target, pin,
            Output: output == null ? null : At(output)), ct).Report;

    public WorkflowTests()
    {
        Write("kit.workflow.json", Workflow);
        Write("assets.json", Manifest);
        var engine = new DocumentEngine(renderer: _renderer);
        foreach (var name in new[] { "icon", "second" })
        {
            var doc = engine.CreateDocument(name, 16, 16);
            engine.AddNode(doc, null, new NewNodeSpec
            {
                Type = "rectangle",
                Name = "mark",
                Width = 16,
                Height = 16,
                Fill = "#224466"
            });
            Write(name + ".json", engine.ToJson(doc));
        }
    }

    [Fact]
    public async Task SelectedProductsMatchColdBuildWithoutOpeningUnselectedSources()
    {
        var trace = Run("trace");
        Assert.False(trace.Saved);
        Assert.Equal(2, trace.Counts["direct"]);
        Assert.Equal(1, trace.Counts["external"]);
        Assert.Equal(1, trace.Counts["missing"]);
        var plan = JsonSerializer.SerializeToElement(Run("trace", "ui.png").Cases[0], JsonSerializerOptions.Web);
        var source = plan.GetProperty("dependencies")[0];
        Assert.Equal("signal", source.GetProperty("recipe").GetString());
        Assert.Equal(2, source.GetProperty("outputs").GetArrayLength());
        Assert.Equal(2, Run("trace", "source:icon.json").Total);
        Assert.Throws<DocumentEngineException>(() => Run("stage", output: "all"));
        Assert.False(Directory.Exists(At("all")));
        var first = Run("stage", "group:icons", "one");
        Assert.Equal(2, first.Total);
        Assert.Equal(["ui.png", "ui.svg"], first.Changed);
        Assert.Equal(first.Revision, Run("stage", "group:icons", "two").Revision);
        Assert.True(File.Exists(At("one/review-001.png")));
        Assert.False(Directory.Exists(At("out")));
        Assert.Throws<DocumentEngineException>(() => Run("stage", "ui.png", "one"));
        File.Copy(At("icon.json"), At("absent.json"));
        var engine = new DocumentEngine(renderer: _renderer);
        await new AssetPipeline(engine, new VectorAssetProducer(engine)).RunAsync(At("assets.json"), false);
        Assert.Equal(File.ReadAllBytes(At("out/a.png")), File.ReadAllBytes(At("one/asset-001.png")));
        Assert.Equal(File.ReadAllBytes(At("out/b.svg")), File.ReadAllBytes(At("one/asset-002.svg")));
        Directory.CreateDirectory(At("installed"));
        File.Copy(At("out/a.png"), At("installed/ui.png"));
        Assert.Empty(Run("stage", "ui.png", "same").Changed);
        File.WriteAllBytes(At("installed/ui.png"), PaintEngine.Png(16, 16, new byte[1024], default));
        var changed = Run("stage", "ui.png", "diff");
        var row = JsonSerializer.SerializeToElement(changed.Cases[0], JsonSerializerOptions.Web);
        Assert.Equal(256, row.GetProperty("delta").GetProperty("changedPixels").GetInt32());
        Assert.Equal("different", row.GetProperty("status").GetString());
    }

    [Theory]
    [InlineData("out")]
    [InlineData("OUT/")]
    [InlineData("installed")]
    [InlineData("INSTALLED/")]
    [InlineData("installed/sub")]
    [InlineData("out/sub")]
    [InlineData("absent.json")]
    public void DestinationIsDisjoint(string output)
    {
        Assert.Throws<DocumentEngineException>(() => Run("stage", "ui.png", output));
        Assert.False(Directory.Exists(At(output)));
    }

    [Theory]
    [InlineData("ui.png", "../bad.png")]
    [InlineData("ui.svg", "UI.PNG")]
    [InlineData("out/b.svg", "out/a.png")]
    [InlineData("out/b.svg", "Out/b.svg")]
    [InlineData("assets.json", "sub/assets.json")]
    [InlineData("installed", "Out")]
    public void RefuseAmbiguousRoutes(string from, string to)
    {
        Write("kit.workflow.json", Workflow.Replace(from, to));
        Assert.Throws<DocumentEngineException>(() => Run("trace"));
    }

    [Fact]
    public void MixedFormatsCompareBytesWhilePngPairsStillRequireValidPixels()
    {
        Write("assets.json", """
            {"version":1,"outputRoot":"out","assets":[{"source":"icon.json","output":"out/a.png"},
            {"source":"icon.json","output":"out/b.webp"},{"source":"icon.json","output":"out/c.png"}]}
            """);
        Write("kit.workflow.json", """
            {"version":1,"manifest":"assets.json","baseline":"installed",
            "routes":{"a.webp":"out/a.png","b.png":"out/b.webp","c.PNG":"out/c.png"},
            "groups":{"icons":["a.webp","b.png","c.PNG"]}}
            """);
        var first = Run("stage", "group:icons", "first");
        Assert.Equal(3, first.Changed.Length);
        Directory.CreateDirectory(At("installed"));
        File.Copy(At("first/asset-002.webp"), At("installed/a.webp"));
        File.Copy(At("first/asset-001.png"), At("installed/b.png"));
        File.Copy(At("first/asset-003.png"), At("installed/c.PNG"));
        var result = Run("stage", "group:icons", "mixed");
        Assert.Equal(["a.webp", "b.png"], result.Changed);
        var rows = JsonSerializer.Deserialize<JsonElement>(File.ReadAllBytes(At("mixed/index.json"))).GetProperty("assets");
        foreach (var index in new[] { 0, 1 })
        {
            Assert.Equal("bytesOnly", rows[index].GetProperty("comparison").GetString());
            Assert.False(rows[index].TryGetProperty("sheet", out _));
            Assert.Equal(rows[1 - index].GetProperty("sha256").GetString(), rows[index].GetProperty("baselineSha256").GetString());
        }
        Assert.Equal("rgba", rows[2].GetProperty("comparison").GetString());
        Assert.Equal(0, rows[2].GetProperty("delta").GetProperty("changedPixels").GetInt32());
        Assert.True(File.Exists(At("mixed/review-001.png")));
        Write("installed/c.PNG", "damaged");
        Assert.Throws<DocumentEngineException>(() => Run("stage", "group:icons", "refused"));
        Assert.False(Directory.Exists(At("refused")));
    }

    [Fact]
    public void StrictSelectorsBudgetsAndCancellation()
    {
        Assert.Throws<DocumentEngineException>(() => Run("trace", "UI.png"));
        Assert.Throws<DocumentEngineException>(() => Run("trace", "source:unknown"));
        Assert.Throws<OperationCanceledException>(() => Run("stage", "ui.png", "preview", ct: new(true)));
        Write("assets.json", Manifest.Replace("\"out/a.png\"", "\"out/a.png\",\"options\":{\"systemFonts\":true}"));
        Assert.Equal(1, Run("trace", "ui.png").Counts["customFonts"]);
        Assert.Throws<DocumentEngineException>(() => Run("stage", "ui.png", "preview"));
        File.Delete(At("icon.json"));
        var missing = JsonSerializer.SerializeToElement(Run("trace", "ui.png").Cases[0], JsonSerializerOptions.Web);
        Assert.Equal("missing", missing.GetProperty("routes")[0].GetProperty("status").GetString());
        Assert.True(missing.GetProperty("routes")[0].GetProperty("customFonts").GetBoolean());
        Write("kit.workflow.json", Workflow.PadRight(262145));
        Assert.Throws<DocumentEngineException>(() => Run("stage", "ui.png", "preview"));
        Assert.False(Directory.Exists(At("preview")));
    }

    [Fact]
    public void ExactProjectPinsAndStrictRequirements()
    {
        DesignReport Setup(string text)
        {
            Write("check.json", text);
            return Run("setup", source: "check.json");
        }
        Assert.Equal("pass", Setup("""{"version":1,"tool":"agd","requires":["image.link","assets.stage"]}""").Verdict);
        var pin = new string('b', 40);
        Assert.Equal(3, Setup($$"""{"version":1,"tool":"agd","requires":["Assets.stage"],"package":"old","revision":"{{pin}}"}""").Findings.Length);
        Assert.Throws<DocumentEngineException>(() => Setup("""{"version":1,"tool":"agd","revision":"unknown"}"""));
        Assert.Throws<DocumentEngineException>(() => Setup("""{"version":1,"tool":"agd","requires":["a","a"]}"""));
        Assert.Throws<JsonException>(() => Setup("""{"version":1,"tool":"agd","tool":"agd"}"""));
        Assert.Throws<DocumentEngineException>(() => Setup("""{"version":1,"tool":"agd"}""".PadRight(16385)));
    }

    [Fact]
    public void LinkPreservesHiddenSamplesAndReopensInCompiler()
    {
        // The paint encoder clears hidden RGB. Use a stored scanline with a nonzero red sample.
        byte[] samples = [9, 0, 0, 0];
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGPgZGBgAAAAKQAKuJp7QQAAAABJRU5ErkJggg==");
        File.WriteAllBytes(At("still.png"), png);
        var pin = Convert.ToHexStringLower(SHA256.HashData(png));
        DesignReport Link(string hash) => Run("link", "icons.mark", "candidate", hash, "still.png");
        Assert.Throws<DocumentEngineException>(() => Link(new string('f', 64)));
        Assert.False(Directory.Exists(At("candidate")));
        Assert.True(Link(pin).Saved);
        Assert.Throws<DocumentEngineException>(() => Link(pin));
        Assert.Equal(png, File.ReadAllBytes(At("still.png")));
        Assert.Equal(samples, LinkedPng.Load(At("candidate"), "image.png", pin).Rgba.ToArray());
        Write("candidate/icon.design.json", DesignCatalog.Example.Replace("\"title\":\"Recruit\"", "\"title\":\"Recruit\",\"icon\":\"icons.mark\""));
        Assert.NotEmpty(Run("inspect", source: "candidate/icon.design.json").Map);
    }

    [Fact]
    public void OnlyFullPrecisionSignificantBitsCanBeRemoved()
    {
        File.WriteAllBytes(At("mark.png"), PaintEngine.Png(1, 1, [12, 33, 47, 255], default));
        string Pin(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(At(path))));
        Write("test.delivery.json", DesignCatalog.DeliveryExample.Replace("PIN", Pin("mark.png")));
        Run("export", output: "site", source: "test.delivery.json");
        const string file = "site/icon-16.png";
        var original = File.ReadAllBytes(At(file));
        Assert.Throws<DocumentEngineException>(() => LinkedPng.FromBytes(original, Pin(file)));
        Run("link", "mark", "candidate", Pin(file), file);
        var strict = LinkedPng.Load(At("candidate"), "image.png", Pin("candidate/image.png"));
        Assert.Equal(RuntimeReview.DecodeCapture(original).Pixels.ToArray(), strict.Rgba.ToArray());
        Assert.Equal(original, File.ReadAllBytes(At(file)));
        original[40] ^= 1;
        File.WriteAllBytes(At(file), original);
        Assert.Throws<DocumentEngineException>(() => Run("link", "mark", "bad", Pin(file), file));
        Assert.False(Directory.Exists(At("bad")));
    }

    [UnixInspectionFact]
    public void RefuseLinkedBaseline()
    {
        Directory.CreateDirectory(At("outside"));
        Directory.CreateSymbolicLink(At("installed"), At("outside"));
        Assert.Throws<DocumentEngineException>(() => Run("stage", "ui.png", "preview"));
        Assert.False(Directory.Exists(At("preview")));
    }

    public void Dispose()
    {
        _fonts.Dispose();
        Directory.Delete(_root, true);
    }
}
