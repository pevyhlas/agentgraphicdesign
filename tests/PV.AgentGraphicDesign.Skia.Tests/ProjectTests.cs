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
    public void GuardedSourceRemainsEditableAfterReservedDestinationRefusal()
    {
        var source = FileAt("shop.design.json");
        var revision = Service.Run(new("inspect", source)).Report.Revision;
        Assert.Throws<DocumentEngineException>(() => Build("shop.design.json.lock/"));
        Assert.False(Directory.Exists(source + ".lock"));
        Assert.True(Service.Run(new("edit", source, Expected: revision,
            Edits: [new("shop.recruit.title", new(Text: "Scout"))])).Report.Saved);
    }

    [Theory]
    [InlineData("shop.design.json.exceptions.json")]
    [InlineData("night.theme.json/")]
    [InlineData("NIGHT.THEME.JSON")]
    public void FreshOutputCannotOccupyAnOptionalInput(string output)
    {
        if (output.StartsWith("night", StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(FileAt("night.theme.json"));
            // The bundled fallback provides only the default state.
            var catalog = JsonNode.Parse(File.ReadAllText(Project))!;
            catalog["families"]!["controls"]!["variants"]!.AsObject().Remove("hover");
            File.WriteAllText(Project, catalog.ToJsonString());
        }
        var before = Service.Run(new("inspect", Project)).Report;
        Assert.Contains("Reserve", Assert.Throws<DocumentEngineException>(() => Build(output)).Message);
        Assert.False(Directory.Exists(FileAt(output)));
        Assert.Equal(before.Revision, Service.Run(new("inspect", Project)).Report.Revision);
        Assert.True(Build("exports").Saved);
    }

    [Theory]
    [InlineData("future-shape", "normal", "unknown native node")]
    [InlineData("rectangle", "future-mode", "STYLE007")]
    public void RefuseUnsupportedNativeContent(string type, string blend, string expected)
    {
        File.WriteAllText(Project, """{"version":1,"families":{"badges":{"subjects":{"a":"copy.agd.json"},"variants":{"base":{}},"scales":[1]}}}""");
        File.WriteAllText(FileAt("copy.agd.json"), """
            {"version":1,"id":"00000000-0000-0000-0000-000000000001","name":"future","revn":1,
             "canvas":{"width":100,"height":100},"root":{"type":"frame","width":100,"height":100,
             "id":"00000000-0000-0000-0000-000000000002","children":[{"type":"TYPE","order":"a0",
             "id":"00000000-0000-0000-0000-000000000003","width":10,"height":10,"style":{"blendMode":"MODE"}}]}}
            """.Replace("TYPE", type).Replace("MODE", blend));
        var error = Assert.Throws<DocumentEngineException>(() => Build("bad"));
        Assert.Contains("badges.a.base.1x", error.Message);
        Assert.Contains(expected, error.Message);
        Assert.False(Directory.Exists(FileAt("bad")));
    }

    [Fact]
    public void RefuseClippedTextBeforePublishing()
    {
        File.WriteAllText(Project, """{"version":1,"families":{"buttons":{"subjects":{"a":"shop.design.json"},"variants":{"idle":{}},"scales":[1]}}}""");
        File.WriteAllText(FileAt("shop.design.json"), """{"version":1,"theme":"night","canvas":[100,4],"text":"label","value":"Play"}""");
        var error = Assert.Throws<DocumentEngineException>(() => Build("bad"));
        Assert.Contains("buttons.a.idle.1x: label", error.Message);
        Assert.Matches("ink|overflow", error.Message);
        Assert.False(Directory.Exists(FileAt("bad")));
    }

    [Fact]
    public void SystemEditsInvalidateOnlySemanticFamilyAndStaleDesignEdits()
    {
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
    public void SharedPinEditsRebuildBothConsumersOnlyInTheSelectedTheme()
    {
        var source = FileAt("shop.design.json");
        var design = JsonNode.Parse(File.ReadAllText(source))!;
        design["children"]![0]!["icon"] = "icons.mark";
        File.WriteAllText(source, design.ToJsonString());
        File.WriteAllText(FileAt("other.design.json"), design.ToJsonString());
        File.WriteAllText(FileAt("day.theme.json"), DesignCatalog.Night.Replace("\"night\"", "\"day\""));
        File.WriteAllText(Project, """
            {"version":1,"families":{"ui":{"subjects":{"shop":"shop.design.json","other":"other.design.json"},
            "variants":{"sun":{"theme":"day"},"moon":{}},"scales":[1]}}}
            """);
        JsonObject Pin(string name, string bytes)
        {
            var png = Convert.FromBase64String(bytes);
            File.WriteAllBytes(FileAt(name), png);
            return new JsonObject
            {
                ["file"] = name,
                ["width"] = 8,
                ["height"] = 8,
                ["provenance"] = "test",
                ["sha256"] = Convert.ToHexStringLower(SHA256.HashData(png))
            };
        }
        var red = Pin("red.png", "iVBORw0KGgoAAAANSUhEUgAAAAgAAAAICAYAAADED76LAAAAFklEQVR4nGP8z8DwnwEPYMInOXwUAAASWwIOH0pJXQAAAABJRU5ErkJggg==");
        var blue = Pin("blue.png", "iVBORw0KGgoAAAANSUhEUgAAAAgAAAAICAYAAADED76LAAAAFklEQVR4nGNkYPj/nwEPYMInOXwUAAAQXQIOZWZ6QQAAAABJRU5ErkJggg==");
        var green = Pin("green.png", "iVBORw0KGgoAAAANSUhEUgAAAAgAAAAICAYAAADED76LAAAAFUlEQVR4nGNkaGD4z4AHMOGTHD4KAI9TAY/hiV3+AAAAAElFTkSuQmCC");
        red["themes"] = new JsonObject { ["night"] = blue };
        var map = FileAt("design.assets.json");
        File.WriteAllText(map, new JsonObject { ["icons.mark"] = red }.ToJsonString());
        var previous = Build("first").Revision;
        var prior = "first";
        foreach (var (theme, name, selector) in new[] { (null, "sun", "default"), ("night", "moon", "theme:night") })
        {
            var impact = Service.Run(new("impact", Project, "pin:design.assets.json:icons.mark:" + selector)).Report;
            Assert.Equal(2, impact.Total);
            var guard = Service.Run(new("inspect", source)).Report.Revision;
            var before = Service.Run(new("inspect", map)).Report.Revision;
            var edit = new DesignRequest("edit", map, "icons.mark", before,
                Input: JsonSerializer.SerializeToElement(green), Themes: theme == null ? null : [theme]);
            Assert.True(Service.Run(edit).Report.Saved);
            Assert.NotEqual(guard, Service.Run(new("inspect", source)).Report.Revision);
            Assert.Throws<DocumentEngineException>(() => Service.Run(edit));
            var warm = Service.Run(new("build", Project, Expected: previous, Previous: FileAt(prior), Output: FileAt(name))).Report;
            Assert.Equal(2, warm.Counts["changed"]);
            Assert.Equal(2, warm.Counts["reused"]);
            Assert.All(warm.Changed, target => Assert.EndsWith($".{name}.1x", target));
            Assert.Equal(Build(name + "-cold").Revision, warm.Revision);
            foreach (var file in Directory.GetFiles(FileAt(name), "*.png"))
            {
                var filename = Path.GetFileName(file);
                var actual = File.ReadAllBytes(file);
                Assert.Equal(File.ReadAllBytes(Path.Combine(FileAt(name + "-cold"), filename)), actual);
                var original = File.ReadAllBytes(Path.Combine(FileAt(prior), filename));
                Assert.Equal(filename.Contains("." + name + "."), !actual.SequenceEqual(original));
            }
            prior = name;
            previous = warm.Revision;
        }
    }

    [Fact]
    public void CompiledOverridesAndSelectedPinsDetermineReuseWhileGuardsSeeWholeFiles()
    {
        var source = FileAt("shop.design.json");
        var shop = JsonNode.Parse(File.ReadAllText(source))!;
        shop["children"]![0]!["icon"] = "mark.red";
        File.WriteAllText(source, shop.ToJsonString());
        var other = shop.DeepClone();
        foreach (var card in other["children"]!.AsArray()) card!["gap"] = "space.sm";
        other["children"]![0]!["icon"] = "mark.blue";
        File.WriteAllText(FileAt("other.design.json"), other.ToJsonString());
        var catalog = JsonNode.Parse(File.ReadAllText(Project))!;
        catalog["families"]!["controls"]!["subjects"]!["other"] = "other.design.json";
        File.WriteAllText(Project, catalog.ToJsonString());
        var pins = new JsonObject();
        const string red = "iVBORw0KGgoAAAANSUhEUgAAAAgAAAAICAYAAADED76LAAAAFklEQVR4nGP8z8DwnwEPYMInOXwUAAASWwIOH0pJXQAAAABJRU5ErkJggg==";
        const string blue = "iVBORw0KGgoAAAANSUhEUgAAAAgAAAAICAYAAADED76LAAAAFklEQVR4nGNkYPj/nwEPYMInOXwUAAAQXQIOZWZ6QQAAAABJRU5ErkJggg==";
        const string green = "iVBORw0KGgoAAAANSUhEUgAAAAgAAAAICAYAAADED76LAAAAFUlEQVR4nGNkaGD4z4AHMOGTHD4KAI9TAY/hiV3+AAAAAElFTkSuQmCC";
        void SetPin(string key, string png)
        {
            var data = Convert.FromBase64String(png);
            File.WriteAllBytes(FileAt(key + ".png"), data);
            pins[key] = new JsonObject
            {
                ["file"] = key + ".png",
                ["width"] = 8,
                ["height"] = 8,
                ["provenance"] = "test",
                ["sha256"] = Convert.ToHexStringLower(SHA256.HashData(data))
            };
            File.WriteAllText(FileAt("design.assets.json"), pins.ToJsonString());
        }
        SetPin("mark.red", red);
        SetPin("mark.blue", blue);
        var pin = Build("first").Revision;
        var before = Service.Run(new("inspect", source)).Report.Revision;
        void Check(string name, string subject)
        {
            var warm = Build(name, pin);
            Assert.Equal(4, warm.Counts["changed"]);
            Assert.Equal(4, warm.Counts["reused"]);
            Assert.All(warm.Changed, target => Assert.StartsWith($"controls.{subject}.", target));
            Assert.Equal(Build(name + "-cold").Revision, warm.Revision);
            foreach (var file in Directory.GetFiles(FileAt(name)))
                Assert.Equal(File.ReadAllBytes(file), File.ReadAllBytes(Path.Combine(FileAt(name + "-cold"), Path.GetFileName(file))));
        }
        SetPin("mark.blue", green);
        Assert.Throws<DocumentEngineException>(() => Service.Run(new("edit", source, Expected: before,
            Edits: [new("shop.recruit.title", new(Text: "Scout"))])));
        Check("artwork", "other");
        SetPin("mark.blue", blue);
        File.WriteAllText(FileAt("common.system.json"), DesignCatalog.SystemExample.Replace("space.sm", "space.md"));
        Check("defaults", "shop");
        File.WriteAllText(FileAt("common.system.json"), DesignCatalog.SystemExample.Replace("\"components\":{",
            "\"components\":{\"unused\":{\"defaults\":{\"gap\":\"space.sm\"}},"));
        Assert.Equal(8, Build("unused", pin).Counts["reused"]);
        Assert.Throws<DocumentEngineException>(() => Service.Run(new("edit", source, Expected: before,
            Edits: [new("shop.recruit.title", new(Text: "Scout"))])));
    }

    [Fact]
    public void HoverEditRebuildsOnlyItsScalesAndExpiresFullDesignGuard()
    {
        var source = FileAt("shop.design.json");
        var theme = FileAt("night.theme.json");
        var prior = Service.Run(new("inspect", source)).Report;
        var pin = Build("first").Revision;
        var config = JsonNode.Parse(File.ReadAllText(theme))!;
        config["roles"]!["card.hover"]!["background"] = "ink.muted";
        File.WriteAllText(theme, config.ToJsonString());
        Assert.Equal(4, Service.Run(new("impact", Project, "night.theme.json")).Report.Total);
        Assert.Equal(2, Service.Run(new("impact", Project, "card.hover")).Report.Total);
        Assert.Throws<DocumentEngineException>(() => Service.Run(new("edit", source, Expected: prior.Revision,
            Edits: [new("shop.recruit.title", new(Text: "Scout"))])));
        var diff = Service.Run(new("diff", Project, Previous: FileAt("first"), Expected: pin)).Report;
        Assert.Equal(["controls.shop.hover.1x", "controls.shop.hover.2x"], diff.Changed);
        Assert.Equal(2, diff.Counts["unchanged"]);
        var warm = Build("warm", pin);
        Assert.Equal(diff.Changed, warm.Changed);
        Assert.Equal(2, warm.Counts["reused"]);
        Assert.Equal(Build("cold").Revision, warm.Revision);
        foreach (var file in Directory.GetFiles(FileAt("cold")))
            Assert.Equal(File.ReadAllBytes(file), File.ReadAllBytes(Path.Combine(FileAt("warm"), Path.GetFileName(file))));
        Assert.NotEqual(File.ReadAllBytes(FileAt("first/controls.shop.hover.1x.png")),
            File.ReadAllBytes(FileAt("warm/controls.shop.hover.1x.png")));
    }

    [Fact]
    public void UnusedChangesStillInvalidateEditsAndInvalidTokensStillFail()
    {
        var source = FileAt("shop.design.json");
        var prior = Service.Run(new("inspect", source)).Report;
        var pin = Build("first").Revision;
        var theme = FileAt("night.theme.json");
        var config = JsonNode.Parse(File.ReadAllText(theme))!;
        config["colors"]!["spare"] = "#112233";
        File.WriteAllText(theme, config.ToJsonString());
        Assert.Throws<DocumentEngineException>(() => Service.Run(new("edit", source, Expected: prior.Revision,
            Edits: [new("shop.recruit.title", new(Text: "Scout"))])));
        var warm = Build("warm", pin);
        Assert.Equal(pin, warm.Revision);
        Assert.Equal(4, warm.Counts["reused"]);
        config["colors"]!["spare"] = "{spare}";
        File.WriteAllText(theme, config.ToJsonString());
        Assert.Contains("cyclic", Assert.Throws<DocumentEngineException>(() => Build("bad", pin)).Message);
        Assert.False(Directory.Exists(FileAt("bad")));
    }

    [Theory]
    [InlineData("alias", 2)]
    [InlineData("override", 0)]
    [InlineData("lineHeight", 4)]
    [InlineData("radius", 2)]
    [InlineData("spacing", 4)]
    public void EffectiveInputsMatchFreshRendering(string change, int changed)
    {
        var theme = FileAt("night.theme.json");
        var config = JsonNode.Parse(File.ReadAllText(theme))!;
        var hover = config["roles"]!["card.hover"]!;
        var colors = config["colors"]!;
        colors["accent"] = "{surface.card}";
        colors["highlight"] = "{accent}";
        hover["background"] = "highlight";
        config["spacing"]!["curve"] = 6;
        hover["radius"] = "curve";
        File.WriteAllText(theme, config.ToJsonString());
        var pin = Build("first").Revision;
        switch (change)
        {
            case "alias": colors["accent"] = "{ink.muted}"; break;
            case "override": hover["gap"] = "space.lg"; break; // notice supplies its own gap
            case "lineHeight": config["type"]!["type.body"]!["lineHeight"] = 1.5; break;
            case "radius": config["spacing"]!["curve"] = 10; break;
            case "spacing": config["spacing"]!["space.md"] = 20; break;
        }
        File.WriteAllText(theme, config.ToJsonString());
        var result = Build("warm", pin);
        Assert.Equal(changed, result.Changed.Length);
        Assert.Equal(Build("cold").Revision, result.Revision);
        foreach (var file in Directory.GetFiles(FileAt("cold")))
            Assert.Equal(File.ReadAllBytes(file), File.ReadAllBytes(Path.Combine(FileAt("warm"), Path.GetFileName(file))));
    }

    [Fact]
    public void DamageRepairsButPairedIndexSubstitutionRefusesBeforePublication()
    {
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
        File.WriteAllText(Project, DesignCatalog.Project.Replace(from, to));
        Assert.Throws<DocumentEngineException>(() => Build("bad"));
        Assert.False(Directory.Exists(FileAt("bad")));
    }

    [Fact]
    public void CaptureHonorsRegionalToleranceAndRejectsOutOfBounds()
    {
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
