using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using PV.AgentGraphicDesign.Core;
using PV.AgentGraphicDesign.Core.Compiler;
using PV.AgentGraphicDesign.Core.Rendering;
using Xunit;

namespace PV.AgentGraphicDesign.Skia.Tests;

public sealed class ProjectTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("agd-family-").FullName;
    private readonly SkiaTextMeasurer _fonts = new(new FontPolicy { SystemFonts = false });
    private string FileAt(string file) => Path.Combine(_root, file);
    private string Project => FileAt("ui.project.json");
    private DesignService Service => new(_fonts, new SkiaRenderer());
    private DesignReport Build(string output, string? pin = null) =>
        Service.Run(new("build", Project, Expected: pin, Previous: pin == null ? null : FileAt("first"), Output: FileAt(output))).Report;

    public ProjectTests()
    {
        var guide = JsonSerializer.SerializeToElement(DesignCatalog.Topic("project"));
        foreach (var (key, name) in new[] { ("project", "ui.project.json"), ("design", "shop.design.json"), ("system", "common.system.json"), ("theme", "night.theme.json") })
            File.WriteAllText(FileAt(name), guide.GetProperty(key).GetRawText());
    }

    [Fact]
    public void SystemEditsInvalidateOnlySemanticFamilyAndStaleDesignEdits()
    {
        if (!OperatingSystem.IsLinux()) return;
        var source = FileAt("shop.design.json");
        var report = Service.Run(new("inspect", source)).Report;
        Assert.Contains("common.system.json#/components/notice/defaults/gap", JsonSerializer.Serialize(report.Map));
        Service.Run(new("export", source, Output: FileAt("copy.agd.json")));
        var project = JsonNode.Parse(File.ReadAllText(Project))!;
        project["families"]!["badges"] = JsonNode.Parse("""{"subjects":{"a":"copy.agd.json"},"variants":{"level1":{}},"scales":[1]}""");
        File.WriteAllText(Project, project.ToJsonString());
        Assert.Equal(4, Service.Run(new("impact", Project, "components.notice")).Report.Total);
        Assert.Equal(0, Service.Run(new("impact", Project, "components.Notice")).Report.Total);
        var first = Build("first");
        File.WriteAllText(FileAt("common.system.json"), DesignCatalog.SystemExample.Replace("space.sm", "space.md"));
        Assert.Throws<DocumentEngineException>(() => Service.Run(new("edit", source, Expected: report.Revision,
            Edits: [new("shop.recruit.title", new(Text: "Scout"))])));
        var warm = Build("warm", first.Revision);
        Assert.Equal(4, warm.Counts["changed"]);
        Assert.Equal(1, warm.Counts["reused"]);
        Assert.Equal(Build("cold").Revision, warm.Revision);
        foreach (var file in Directory.GetFiles(FileAt("warm")))
            Assert.Equal(File.ReadAllBytes(file), File.ReadAllBytes(Path.Combine(FileAt("cold"), Path.GetFileName(file))));
    }

    [Fact]
    public void DamageRepairsButPairedIndexSubstitutionRefusesBeforePublication()
    {
        if (!OperatingSystem.IsLinux()) return;
        var pin = Build("first").Revision;
        var index = FileAt("first/index.json");
        var inventory = JsonNode.Parse(File.ReadAllText(index))!;
        var entry = inventory["products"]![0]!;
        Assert.Equal(16, entry["slice"]![0]!.GetValue<int>());
        Assert.Equal(32, inventory["products"]![1]!["slice"]![0]!.GetValue<int>());
        var other = File.ReadAllBytes(FileAt("first/controls.shop.idle.1x.png"));
        File.WriteAllBytes(FileAt("first/" + entry["file"]!.GetValue<string>()), other);
        var diff = new DesignRequest("diff", Project, Previous: FileAt("first"), Expected: pin);
        Assert.Equal(1, Service.Run(diff).Report.Counts["damaged"]);
        Assert.Equal(pin, Build("repaired", pin).Revision);
        entry["sha256"] = Convert.ToHexStringLower(SHA256.HashData(other));
        File.WriteAllText(index, inventory.ToJsonString());
        Assert.Throws<DocumentEngineException>(() => Service.Run(diff));
        Assert.Throws<DocumentEngineException>(() => Build("bad", pin));
        Assert.False(Directory.Exists(FileAt("bad")));
    }

    [Theory]
    [InlineData("[1,2]", "[1,1]")]
    [InlineData("[1,2]", "[1,5]")]
    [InlineData("[16,16,16,16]", "[960,0,0,0]")]
    [InlineData("shop.design.json", "../shop.design.json")]
    [InlineData("hover\"", "missing\"")]
    public void RefuseBadExpansion(string from, string to)
    {
        if (!OperatingSystem.IsLinux()) return;
        File.WriteAllText(Project, DesignCatalog.Project.Replace(from, to));
        Assert.Throws<DocumentEngineException>(() => Build("bad"));
        Assert.False(Directory.Exists(FileAt("bad")));
    }

    [Fact]
    public void CaptureHonorsRegionalToleranceAndRejectsOutOfBounds()
    {
        if (!OperatingSystem.IsLinux()) return;
        Build("first");
        var request = new DesignRequest("capture", FileAt("first/controls.shop.idle.1x.png"),
            Compare: [FileAt("first/controls.shop.hover.1x.png")], Input: JsonSerializer.Deserialize<JsonElement>(DesignCatalog.CaptureExample));
        Assert.Equal("fail", Service.Run(request).Report.Verdict);
        var relaxed = DesignCatalog.CaptureExample.Replace("\"tolerance\":0", "\"tolerance\":255");
        Assert.Equal("pass", Service.Run(request with { Input = JsonSerializer.Deserialize<JsonElement>(relaxed) }).Report.Verdict);
        Assert.Throws<DocumentEngineException>(() => Service.Run(request with
        {
            Input = JsonSerializer.Deserialize<JsonElement>(relaxed.Replace("280", "960"))
        }));
    }

    public void Dispose()
    {
        _fonts.Dispose();
        Directory.Delete(_root, true);
    }
}
