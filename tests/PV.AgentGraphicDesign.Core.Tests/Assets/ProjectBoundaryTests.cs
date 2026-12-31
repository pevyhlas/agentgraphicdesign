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
