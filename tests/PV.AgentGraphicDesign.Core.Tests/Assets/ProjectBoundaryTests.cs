using System.Net.Sockets;
using System.Text.Json;
using PV.AgentGraphicDesign.Core.Authoring;
using PV.AgentGraphicDesign.Core.Assets;
using PV.AgentGraphicDesign.Core.Compiler;
using PV.AgentGraphicDesign.Core.Paths;
using PV.AgentGraphicDesign.Core.Platform;
using PV.AgentGraphicDesign.Core.Rendering;
using PV.AgentGraphicDesign.Core.Tests.Pixels;
using PV.AgentGraphicDesign.Core.Tests.Rendering;
using PV.AgentGraphicDesign.Skia;
using Xunit;

namespace PV.AgentGraphicDesign.Core.Tests.Assets;

public sealed class ProjectBoundaryTests : IDisposable
{
    private readonly string _root = PlatformPaths.FullPath(Directory.CreateTempSubdirectory("p-").FullName);
    private readonly SkiaTextMeasurer _fonts = new(new FontPolicy { SystemFonts = false });
    private string Full(string name) => Path.Combine(_root, name);
    private DesignService Service => new(_fonts, new SkiaRenderer());
    private string Project => Full("ui.project.json");
    private DesignRequest Build => new("build", Project, Output: Full("output"));

    public ProjectBoundaryTests()
    {
        File.WriteAllText(Project, """
            {"version":1,"families":{"buttons":{"subjects":{"one":"a/./shop.design.json","two":"b/shop.design.json"},
            "variants":{"idle":{}},"scales":[1]}}}
            """);
        var png = StillImportFixture.Png(1, 1, [1, 2, 3, 255]);
        foreach (var dir in new[] { "a/", "b/" })
        {
            Directory.CreateDirectory(Full(dir));
            File.WriteAllText(Full(dir + "common.system.json"), DesignCatalog.SystemExample);
            File.WriteAllText(Full(dir + "night.theme.json"), DesignCatalog.Night);
            File.WriteAllText(Full(dir + "shop.design.json"), """
                {"version":1,"canvas":[256,256],"card":"shop","theme":"night","title":"Play",
                "system":"common","use":"notice","icon":"gem"}
                """);
            File.WriteAllBytes(Full(dir + "gem.png"), png);
            File.WriteAllText(Full(dir + "design.assets.json"), JsonSerializer.Serialize(new
            {
                gem = new { file = "./gem.png", width = 1, height = 1, sha256 = StillImportFixture.Hash(png), provenance = "fixture" }
            }));
        }
    }

    [InspectionFact]
    public void NestedInputsUseNormalizedProjectRelativeNames()
    {
        foreach (var file in new[] { "common.system.json", "night.theme.json", "shop.design.json", "shop.design.json.exceptions.json", "gem.png", "design.assets.json" })
        {
            var report = Service.Run(new("impact", Project, "a/" + file)).Report;
            Assert.Contains("buttons.one.", JsonSerializer.Serialize(Assert.Single(report.Cases)));
            Assert.Empty(Service.Run(new("impact", Project, file)).Report.Cases);
        }
        Assert.Equal(2, Service.Run(new("impact", Project, "assets.gem")).Report.Total);
    }

    [InspectionFact]
    public void ExactPinImpactIncludesTheOwningLibraryAndWholeKey()
    {
        foreach (var dir in new[] { "a/", "b/" })
        {
            var manifest = Full(dir + "design.assets.json");
            var source = Full(dir + "shop.design.json");
            File.WriteAllText(manifest, File.ReadAllText(manifest).Replace("\"gem\":", "\"gem.blue\":"));
            File.WriteAllText(source, File.ReadAllText(source).Replace("\"gem\"", "\"gem.blue\""));
        }
        Assert.Equal(2, Service.Run(new("impact", Project, "assets.gem")).Report.Total);
        const string slot = "pin:a/design.assets.json:gem.blue:default";
        Assert.Contains("buttons.one.", JsonSerializer.Serialize(Assert.Single(Service.Run(new("impact", Project, slot)).Report.Cases)));
        Assert.Empty(Service.Run(new("impact", Project, "pin:a/design.assets.json:gem:default")).Report.Cases);
        Assert.Contains(slot, JsonSerializer.Serialize(Service.Run(new("inspect", Project)).Report.Cases));
    }

    [InspectionFact]
    public void ReplacementVerifiesMediaAndPreservesEscapesAndOtherSlots()
    {
        const string key = "gem.blue";
        var path = Full("a/design.assets.json");
        var old = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(path)).GetProperty("gem").GetRawText();
        var untouched = "\"themes\" : { \"dawn\" : " + old.Replace("fixture", @"\u0066ixture") + " }";
        string Library(string extra) => "{\n  \"gem.blue\" : {" + extra + "," + old[1..] + ", \"gem\": " + old + "\n}\n";
        var original = Library(untouched);
        File.WriteAllText(path, original);
        var request = new DesignRequest("inspect", path, key);
        var before = Service.Run(request).Report.Revision;
        var input = old.Replace("fixture", "updated");
        var edit = request with { Action = "edit", Expected = before, Input = JsonSerializer.Deserialize<JsonElement>(input) };
        foreach (var invalid in new[] { input.Replace("./gem.png", "../b/gem.png"), input.Replace("\"width\":1", "\"width\":2"),
            input.Replace("\"sha256\":\"", "\"sha256\":\"0"), input.Replace("\"file\":", "\"border\":1,\"file\":"),
            input.Replace("\"file\":", "\"themes\":{},\"file\":"), input.Replace("\"file\":", "\"file\":\"x\",\"file\":") })
        {
            var error = Record.Exception(() => Service.Run(edit with { Input = JsonSerializer.Deserialize<JsonElement>(invalid) }));
            Assert.True(error is JsonException or DocumentEngineException, error?.ToString());
            Assert.Equal(original, File.ReadAllText(path));
        }
        Assert.Throws<DocumentEngineException>(() => Service.Run(edit with { Themes = ["missing"] }));
        Assert.Throws<DocumentEngineException>(() => Service.Run(edit with { Target = "unknown" }));
        Assert.Throws<DocumentEngineException>(() => Service.Run(edit with { Expected = null }));
        var preview = Service.Run(edit with { Action = "preview" });
        Assert.NotNull(preview.Thumbnail);
        Assert.Equal(before, preview.Report.Revision);
        Assert.False(File.Exists(path + ".lock"));
        Assert.Equal(original, File.ReadAllText(path));
        var saved = Service.Run(edit).Report;
        Assert.Equal(original.Replace("," + old[1..], "," + input[1..]), File.ReadAllText(path));
        Assert.Equal(saved.Revision, Service.Run(request).Report.Revision);
        Assert.Equal("STALE_DESIGN", Assert.Throws<DocumentEngineException>(() => Service.Run(edit with { Themes = ["dawn"] })).Code);
        foreach (var invalid in new[] { untouched + "," + untouched, "\"themes\":{\"a\":null}",
            "\"themes\":{\"a.b\":" + old + "}", "\"themes\":{\"a\":{\"themes\":{}," + old[1..] + "}",
            "\"themes\":{" + string.Join(",", Enumerable.Range(1, 9).Select(i => $"\"t{i}\":{old}")) + "}" })
        {
            File.WriteAllText(path, Library(invalid));
            Assert.Throws<JsonException>(() => Service.Run(request));
        }
    }

    [InspectionFact]
    public void BorderInsertionPreservesThemeBytesAtLibraryLimitAndRefusesOneExtraByte()
    {
        var path = Full("a/design.assets.json");
        var pixels = new byte[36];
        pixels[19] = 255;
        var png = StillImportFixture.Png(3, 3, pixels);
        File.WriteAllBytes(Full("a/gem.png"), png);
        var pin = JsonSerializer.Serialize(new { file = "gem.png", width = 3, height = 3, sha256 = StillImportFixture.Hash(png), provenance = "fixture" });
        var body = "{\"gem\":" + pin[..^1] + ", \"themes\" : { \"night\" : " + pin + " }";
        const string extra = ",\"border\":1";
        var replacement = JsonSerializer.Deserialize<JsonElement>(pin[..^1] + extra + "}");
        foreach (var size in new[] { 65537, 65536 })
        {
            var before = (body + "}}").PadRight(size - extra.Length);
            File.WriteAllText(path, before);
            var edit = new DesignRequest("edit", path, "gem", Service.Run(new("inspect", path)).Report.Revision, Input: replacement);
            if (size > 65536)
            {
                Assert.Throws<JsonException>(() => Service.Run(edit));
                Assert.Equal(before, File.ReadAllText(path));
                Assert.False(File.Exists(path + ".lock"));
                continue;
            }
            Assert.True(Service.Run(edit).Report.Saved);
            Assert.Equal(before.Insert(body.Length, extra), File.ReadAllText(path));
            Assert.Equal(size, File.ReadAllBytes(path).Length);
        }
    }

    [InspectionFact]
    public void NullThemeMapCannotSelectOrOverwriteTheDefault()
    {
        var path = Full("a/design.assets.json");
        var valid = File.ReadAllText(path);
        var pin = JsonSerializer.Deserialize<JsonElement>(valid).GetProperty("gem");
        var malformed = valid.Replace("\"file\":", "\"themes\":null,\"file\":");
        File.WriteAllText(path, malformed);
        var expected = StillImportFixture.Hash(File.ReadAllBytes(path));
        Assert.Throws<JsonException>(() => Service.Run(new("inspect", path)));
        Assert.Throws<JsonException>(() => Service.Run(new("check", Full("a/shop.design.json"))));
        Assert.Throws<JsonException>(() => Service.Run(new("edit", path, "gem", expected, Input: pin)));
        Assert.False(File.Exists(path + ".lock"));
        Assert.Equal(malformed, File.ReadAllText(path));
    }

    private AssetPathPolicy Inventory(Func<string, int> extra) => new(true, parent =>
    {
        if (parent == _root || AssetPaths.Within(parent, _root))
            return Directory.EnumerateFileSystemEntries(parent).Concat(Enumerable.Range(0, extra(parent)).Select(i => "extra" + i));
        return [Path.Combine(parent, PlatformPaths.RelativePath(parent, _root).Split(Path.DirectorySeparatorChar)[0])];
    }, path => File.Exists(path) || Directory.Exists(path),
        (path, ct) => AssetPaths.Inspect(path, true, true, PlatformCapability.AssetPipeline, ct));

    [InspectionFact]
    public void LibraryReservesLockAndTemporaryFileBeforeWritingAndRechecksUnderLock()
    {
        var dir = Full("a");
        var path = Full("a/design.assets.json");
        var lockFile = path + ".lock";
        var original = File.ReadAllText(path);
        var pin = JsonSerializer.Deserialize<JsonElement>(original.Replace("fixture", "next")).GetProperty("gem");
        var edit = new DesignRequest("edit", path, "gem", Service.Run(new("inspect", path)).Report.Revision, Input: pin);
        foreach (var existing in new[] { false, true })
        {
            if (existing) File.WriteAllText(lockFile, "");
            var space = AssetPaths.MaxInventoryEntries - Directory.EnumerateFileSystemEntries(dir).Count();
            var required = existing ? 1 : 2;
            for (int free = 0; free < required; free++)
            {
                var policy = Inventory(parent => parent == dir ? space - free : 0);
                Assert.Equal(EngineErrors.ResourceLimit, Assert.Throws<DocumentEngineException>(() =>
                    Service.Run(edit, default, policy)).Code);
                Assert.Equal(existing, File.Exists(lockFile));
                Assert.Equal(original, File.ReadAllText(path));
            }
            if (existing)
            {
                int scans = 0;
                var changed = Inventory(parent => parent != dir ? 0 : ++scans == 1 ? space - 1 : space);
                Assert.Equal(EngineErrors.ResourceLimit, Assert.Throws<DocumentEngineException>(() =>
                    Service.Run(edit, default, changed)).Code);
                Assert.Equal(original, File.ReadAllText(path));
            }
            var exact = Inventory(parent => parent == dir ? space - required : 0);
            Assert.True(Service.Run(edit, default, exact).Report.Saved);
            File.WriteAllText(path, original);
        }
    }

    [InspectionFact]
    public void ThemeMatrixSharesOneDirectoryScanAllowance()
    {
        var path = Full("a/design.assets.json");
        var original = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(path)).GetProperty("gem");
        var themes = new Dictionary<string, object>();
        var padded = new HashSet<string>();
        for (int i = 0; i < 8; i++)
        {
            var name = "theme" + i;
            var folder = "a/" + name;
            Directory.CreateDirectory(Full(folder + "/art"));
            padded.Add(Full(folder));
            padded.Add(Full(folder + "/art"));
            File.Copy(Full("a/gem.png"), Full(folder + "/art/gem.png"));
            File.WriteAllText(Full(folder + ".theme.json"), DesignCatalog.Night.Replace("\"night\"", "\"" + name + "\""));
            themes.Add(name, JsonSerializer.Deserialize<JsonElement>(original.GetRawText().Replace("./gem.png", name + "/art/gem.png")));
        }
        File.WriteAllText(path, "{\"gem\":{\"themes\":" + JsonSerializer.Serialize(themes) + "," + original.GetRawText()[1..] + "}");
        AssetPathPolicy Policy() => Inventory(parent => padded.Contains(parent) ? AssetPaths.MaxInventoryEntries - 1 : 0);
        var all = new DesignRequest("test", Full("a/shop.design.json"), Themes: themes.Keys.ToArray());
        Assert.Equal(7, Service.Run(all with { Themes = themes.Keys.Take(7).ToArray() }, default, Policy()).Report.Cases.Length);
        Assert.Equal(EngineErrors.ResourceLimit, Assert.Throws<DocumentEngineException>(() =>
            Service.Run(all, default, Policy())).Code);
    }

    [InspectionFact]
    public void GuardRechecksBothSourceAndMediaAfterPreview()
    {
        var path = Full("a/design.assets.json");
        var original = File.ReadAllText(path);
        var input = JsonSerializer.Deserialize<JsonElement>(original.Replace("fixture", "next")).GetProperty("gem");
        var edit = new DesignRequest("edit", path, "gem", Service.Run(new("inspect", path)).Report.Revision, Input: input, Preview: true);
        foreach (var manifest in new[] { true, false })
        {
            File.WriteAllText(path, original);
            var service = new DesignService(_fonts, new SkiaRenderer(), file =>
            {
                if (file == path + ".lock")
                {
                    if (manifest) File.WriteAllText(path, original + "\n");
                    else File.WriteAllBytes(Full("a/gem.png"), [0]);
                }
                return file;
            });
            Assert.Equal(manifest ? "STALE_DESIGN" : "IMAGE_HASH_MISMATCH",
                Assert.Throws<DocumentEngineException>(() => service.Run(edit)).Code);
            Assert.Equal(manifest ? original + "\n" : original, File.ReadAllText(path));
        }
    }

    [InspectionFact]
    public void MatrixLoadsOnlySelectedMediaAndNeverFallsBackAfterFailure()
    {
        var path = Full("a/design.assets.json");
        var source = Full("a/shop.design.json");
        var original = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(path)).GetProperty("gem").GetRawText();
        var missing = original.Replace("gem.png", "gone.png");
        File.WriteAllText(Full("a/day.theme.json"), DesignCatalog.Night.Replace("\"night\"", "\"day\""));
        void Set(string first, string second) =>
            File.WriteAllText(path, "{\"gem\":{\"themes\":{\"day\":" + second + "}," + first[1..] + "}");
        Set(missing, original);
        var test = new DesignRequest("test", source, Themes: ["day"]);
        Assert.Single(Service.Run(test).Report.Cases);
        Assert.Throws<DocumentEngineException>(() => Service.Run(test with { Themes = ["night"] }));
        var before = Service.Run(new("inspect", path, "gem")).Report;
        Assert.False(JsonSerializer.SerializeToElement(before.Cases)[0].GetProperty("mediaVerified").GetBoolean());
        Set(original, missing);
        Assert.Throws<DocumentEngineException>(() => Service.Run(test));
        Assert.Single(Service.Run(test with { Themes = ["night"] }).Report.Cases);
    }

    [UnixInspectionTheory]
    [InlineData("night.theme.json")]
    [InlineData("shop.design.json.exceptions.json")]
    [InlineData("design.assets.json")]
    public void DependenciesMustBeRegularFiles(string name)
    {
        var target = Full("a/" + name);
        File.Delete(target);
        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        socket.Bind(new UnixDomainSocketEndPoint(target));
        Assert.Equal(EngineErrors.PathEscape, Assert.Throws<DocumentEngineException>(() => Service.Run(Build)).Code);
        Assert.False(Directory.Exists(Build.Output));
    }

    [InspectionFact]
    public void SharedInventoryGuardsAliasesAndPublicationCapacity()
    {
        Directory.CreateDirectory(Full("Art"));
        var scans = 0;
        AssetPathPolicy Policy(int extra) => new(true, parent =>
        {
            if (parent == _root)
            {
                scans++;
                return Directory.EnumerateFileSystemEntries(parent).Concat(Enumerable.Range(0, extra).Select(i => "extra" + i));
            }
            if (AssetPaths.Within(parent, _root)) return Directory.EnumerateFileSystemEntries(parent);
            return [Path.Combine(parent, PlatformPaths.RelativePath(parent, _root).Split(Path.DirectorySeparatorChar)[0])];
        }, path => File.Exists(path) || Directory.Exists(path),
            (path, ct) => AssetPaths.Inspect(path, true, true, PlatformCapability.AssetPipeline, ct));
        Assert.Throws<DocumentEngineException>(() => Service.Project(Build with { Output = Full("art/new") }, default, Policy(0)));
        Assert.False(Directory.Exists(Full("Art/new")));
        var count = Directory.EnumerateFileSystemEntries(_root).Count();
        Assert.Equal(EngineErrors.ResourceLimit, Assert.Throws<DocumentEngineException>(() =>
            Service.Project(Build, default, Policy(AssetPaths.MaxInventoryEntries - count))).Code);
        Assert.False(Directory.Exists(Build.Output));
        scans = 0;
        Assert.True(Service.Project(Build, default, Policy(0)).Report.Saved);
        Assert.Equal(2, scans);
    }

    [InspectionFact]
    public void ExactAllowancesGeometryAndCropCoordinates()
    {
        File.WriteAllBytes(Full("before.png"), StillImportFixture.Png(3, 1, [1, 2, 3, 255, 0, 0, 0, 255, 0, 0, 0, 255]));
        File.WriteAllBytes(Full("after.png"), StillImportFixture.Png(3, 1, [1, 2, 3, 255, 5, 6, 7, 255, 8, 9, 10, 255]));
        DesignResult Check(int allow, string? target = null) => Service.Run(new("capture", Full("after.png"), target,
            Compare: [Full("before.png")], Preview: true, Input: JsonSerializer.SerializeToElement(new
            {
                regions = new
                {
                    left = new { rect = new { x = 0, y = 0, width = 1, height = 1 } },
                    right = new { rect = new { x = 1, y = 0, width = 2, height = 1 }, allow }
                }
            })));
        Assert.Equal("pass", Check(2).Report.Verdict);
        var failed = Check(1);
        Assert.Equal("right", Assert.Single(failed.Report.Findings).Target);
        Assert.Equal(new RgbaPixel(5, 6, 7, 255), RuntimeReview.DecodeCapture(failed.Thumbnail!).Pixel(0, 0));
        Assert.Equal(new RgbaPixel(1, 2, 3, 255), RuntimeReview.DecodeCapture(Check(1, "left").Thumbnail!).Pixel(0, 0));
        var metrics = new ComponentMetrics(new(0, 0, 3, 1), 0, new(0, 0, 1, 1), 0);
        var input = JsonSerializer.SerializeToElement(new
        {
            regions = new { bar = new { rect = metrics.Bounds, design = metrics, runtime = metrics with { Gap = 1 } } }
        }, JsonSerializerOptions.Web);
        var geometry = Service.Run(new("capture", Full("after.png"), Compare: [Full("after.png")], Input: input));
        Assert.Equal("capture.gap", Assert.Single(geometry.Report.Findings).Rule);
    }

    public void Dispose()
    {
        _fonts.Dispose();
        Directory.Delete(_root, true);
    }
}
