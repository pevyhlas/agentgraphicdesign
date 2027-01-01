using System.Text.Json;
using PV.AgentGraphicDesign.Core.Compiler;
using PV.AgentGraphicDesign.Core.Paths;
using PV.AgentGraphicDesign.Core.Rendering;
using PV.AgentGraphicDesign.Core.Tests.Pixels;
using PV.AgentGraphicDesign.Core.Tests.Rendering;
using PV.AgentGraphicDesign.Skia;
using Xunit;

namespace PV.AgentGraphicDesign.Core.Tests.Assets;

public sealed class LayoutGalleryTests : IDisposable
{
    private readonly string _root = PlatformPaths.FullPath(Directory.CreateTempSubdirectory("layout-").FullName);
    private readonly SkiaTextMeasurer _fonts = new(new FontPolicy { SystemFonts = false });
    private DesignService Service => new(_fonts, new SkiaRenderer());
    private string Full(string name) => Path.Combine(_root, name);
    private string Previous => Full("before.design.json");
    private string Source => Full("current.design.json");
    private DesignRequest Pair => new("gallery", Source, Compare: [Previous], Output: Full("pairs"));
    private const string Title = "shop.recruit.title";
    private static string Long => DesignCatalog.Example.Replace("Recruit", "Recruitment");

    public LayoutGalleryTests()
    {
        File.WriteAllText(Previous, DesignCatalog.Example.Replace("\"shop\"", "\"previous\""));
        File.WriteAllText(Source, Long);
    }

    [InspectionFact]
    public void FullChecksSurviveFocusAndRelativeKeysTrackRepairsAcrossRoots()
    {
        var request = Pair with { Widths = [960, 640] };
        var report = Service.Run(request).Report;
        Assert.Equal("fail", report.Verdict);
        Assert.Equal([Title], report.Changed);
        var added = Assert.Single(report.Added, f => f.Rule == "overflow");
        Assert.Equal(Title, added.Target);
        Assert.Equal("night (authored) 640", added.Case);
        var index = File.ReadAllBytes(Full("pairs/index.json"));
        Assert.Equal(StillImportFixture.Hash(index), report.Revision);
        var doc = JsonSerializer.Deserialize<JsonElement>(index);
        foreach (var file in doc.GetProperty("files").EnumerateObject())
            Assert.Equal(file.Value.GetString(), StillImportFixture.Hash(File.ReadAllBytes(Full("pairs/" + file.Name))));
        var row = doc.GetProperty("cases")[0];
        Assert.True(row.GetProperty("changedPixels").GetInt32() > 0);
        var slot = Assert.Single(row.GetProperty("slots").EnumerateArray(), s => s.GetProperty("target").GetString() == Title);
        var type = slot.GetProperty("after").GetProperty("type");
        Assert.Equal("Inter", type.GetProperty("family").GetString());
        Assert.Equal(700, type.GetProperty("weight").GetInt32());
        Assert.Equal(22, type.GetProperty("size").GetInt32());
        Assert.Equal(1.3, type.GetProperty("lineHeight").GetDouble());
        Assert.Equal(report.Revision, Service.Run(request with { Output = Full("repeat"), Widths = [640, 960] }).Report.Revision);
        var focused = Service.Run(request with { Output = Full("other"), Target = "shop.rescue" }).Report;
        Assert.Equal("fail", focused.Verdict);
        Assert.Empty(focused.Changed);
        Assert.Empty(focused.Added);
        Assert.Contains(focused.Findings, f => f.Target == Title && f.Rule == "overflow");
        var fixedUp = Service.Run(request with { Source = Previous, Compare = [Source], Output = Full("fixed") }).Report;
        Assert.Equal("pass", fixedUp.Verdict);
        Assert.Equal("previous.recruit.title", Assert.Single(fixedUp.Resolved, f => f.Rule == "overflow").Target);
        Assert.Equal(Long, File.ReadAllText(Source));
    }

    [InspectionFact]
    public void MissingEvidenceIsNeverReportedAsARepair()
    {
        File.WriteAllText(Previous, Long);
        File.WriteAllText(Source, DesignCatalog.Example.Replace("\"recruit\"", "\"hire\""));
        var report = Service.Run(Pair with { Widths = [640] }).Report;
        Assert.Equal("incomplete", report.Verdict);
        Assert.Contains(report.Findings, f => f.Target == Title && f.Actual == "missing now");
        Assert.Empty(report.Resolved);
        File.WriteAllText(Source, DesignCatalog.Example.Replace("960,400", "960,410"));
        var sizes = Service.Run(Pair with { Output = Full("sizes") }).Report;
        Assert.Contains(sizes.Findings, f => f.Incomplete && f.Actual == "different canvas heights");
        File.Delete(Previous);
        var gap = Service.Run(Pair with { Output = Full("gap") }).Report;
        Assert.Equal("incomplete", gap.Verdict);
        Assert.Equal(0, gap.Checked);
        Assert.Single(Directory.GetFiles(Full("gap"), "*.png"));
    }

    [InspectionFact]
    public void NoLayoutPreservesNeighboringPairsAndPriorViolationsRemainVisible()
    {
        File.WriteAllText(Previous, Long);
        var result = Service.Run(Pair with { Widths = [1, 640] }).Report;
        Assert.Equal("fail", result.Verdict);
        Assert.Empty(result.Added);
        Assert.Empty(result.Resolved);
        Assert.Contains(result.Findings, f => f.Rule == "layout");
        Assert.Equal(2, Directory.GetFiles(Full("pairs"), "*.png").Length);
        var row = JsonSerializer.Deserialize<JsonElement>(File.ReadAllBytes(Full("pairs/index.json"))).GetProperty("cases")[1];
        Assert.Equal(0, row.GetProperty("changedPixels").GetInt32());
        Assert.Contains(row.GetProperty("continuing").EnumerateArray(), f => f.GetProperty("rule").GetString() == "overflow");
    }

    [InspectionFact]
    public void LackOfSpaceCannotHideInvalidBindingsInEitherTree()
    {
        var invalid = Long.Replace("\"Rescue\"", """{"text":"Rescue","type":"undefined"}""");
        foreach (var bad in new[] { Source, Previous })
        {
            File.WriteAllText(bad, invalid);
            var error = Assert.Throws<DocumentEngineException>(() => Service.Run(Pair with { Widths = [1] }));
            Assert.Equal(EngineErrors.InvalidArguments, error.Code);
            Assert.Contains("rescue.title", error.Message);
            Assert.Empty(Directory.GetDirectories(_root));
            File.WriteAllText(bad, Long);
        }
    }

    [InspectionFact]
    public void ExpansionLimitsApplyEvenWhereTheLayoutCannotFit()
    {
        object nested = new { text = "x", value = "Hello" };
        for (int i = 0; i < 3; i++)
            nested = new { column = new string('b', 61), children = new[] { nested } };
        var source = JsonSerializer.Serialize(new
        {
            version = 1,
            theme = "night",
            canvas = new[] { 960, 400 },
            column = new string('a', 61),
            children = new[] { nested }
        });
        foreach (var bad in new[] { Source, Previous })
        {
            File.WriteAllText(bad, source);
            foreach (var width in new[] { 1, 960 })
            {
                var error = Assert.Throws<DocumentEngineException>(() => Service.Run(Pair with { Widths = [width] }));
                Assert.Equal(EngineErrors.ResourceLimit, error.Code);
                Assert.Empty(Directory.GetDirectories(_root));
            }
            File.WriteAllText(bad, DesignCatalog.Example);
        }
    }

    [InspectionFact]
    public void PartialRolesOnlyBlockTheUnmeasuredProperty()
    {
        var design = """
            {"version":1,"theme":"night","canvas":[300,200],"column":"panel","children":[
              {"text":"label","type":"type.body","color":"ink.primary","value":"Label"}]}
            """;
        File.WriteAllText(Previous, design);
        var dir = Directory.CreateDirectory(Full("current")).FullName;
        var current = Path.Combine(dir, "current.design.json");
        File.WriteAllText(current, design.Replace("ink.primary", "ink.muted"));
        var partial = DesignCatalog.Night.Replace("\"text\":{\"type\":\"type.body\",", "\"text\":{");
        File.WriteAllText(Path.Combine(dir, "night.theme.json"), partial);
        var theme = Full("night.theme.json");
        File.WriteAllText(theme, partial);
        var regression = Pair with { Source = current };
        var repair = Pair with { Source = Previous, Compare = [current], Output = Full("fixed") };
        var bad = Service.Run(regression).Report;
        Assert.Contains(bad.Findings, f => f.Rule == "role" && f.Incomplete);
        Assert.Equal("color.role", Assert.Single(bad.Added).Rule);
        var fixedUp = Service.Run(repair).Report;
        Assert.Equal("incomplete", fixedUp.Verdict);
        Assert.Equal(bad.Added, fixedUp.Resolved);

        File.WriteAllText(theme, partial.Replace("\"text\":{\"color\":\"ink.primary\"}", "\"text\":{}"));
        Assert.Empty(Service.Run(regression with { Output = Full("no-before-color") }).Report.Added);
        Assert.Empty(Service.Run(repair with { Output = Full("no-after-color") }).Report.Resolved);
    }

    [InspectionFact]
    public void MissingHoverCannotEstablishAContrastTransitionInEitherDirection()
    {
        var dir = Directory.CreateDirectory(Full("current")).FullName;
        var current = Path.Combine(dir, "shop.design.json");
        File.WriteAllText(Previous, DesignCatalog.Example);
        File.WriteAllText(current, DesignCatalog.Example);
        static string Hover(string background) => DesignCatalog.Night.Replace("\"roles\":{",
            "\"roles\":{\"card.hover\":{\"background\":\"" + background + "\",\"padding\":\"space.md\",\"gap\":\"space.sm\"},");
        File.WriteAllText(Full("night.theme.json"), Hover("ink.muted"));
        var request = Pair with { Source = current, States = ["hover"] };
        var missing = Service.Run(request).Report;
        Assert.Equal("incomplete", missing.Verdict);
        Assert.Contains(missing.Findings, f => f.Rule == "state" && f.Incomplete);
        Assert.Empty(missing.Resolved);
        Assert.DoesNotContain("Resolved", File.ReadAllText(Full("pairs/index.html")));
        var row = JsonSerializer.Deserialize<JsonElement>(File.ReadAllBytes(Full("pairs/index.json"))).GetProperty("cases")[0];
        Assert.Empty(row.GetProperty("resolved").EnumerateArray());
        var reverse = Service.Run(request with { Source = Previous, Compare = [current], Output = Full("reverse") }).Report;
        Assert.Equal("fail", reverse.Verdict);
        Assert.Equal(6, reverse.Findings.Count(f => f.Rule == "contrast"));
        Assert.Empty(reverse.Added);
        Assert.Contains(reverse.Findings, f => f.Actual == "incomplete reference: state");
        File.WriteAllText(Path.Combine(dir, "night.theme.json"), Hover("surface.card"));
        var repair = Service.Run(request with { Output = Full("repair") }).Report;
        Assert.Equal("pass", repair.Verdict);
        Assert.Equal(6, repair.Resolved.Length);
        Assert.All(repair.Resolved, f => Assert.Equal("contrast", f.Rule));
    }

    [InspectionFact]
    public void MissingAuthoredStateAffectsDescendantsButNotOtherBranches()
    {
        var design = """
            {"version":1,"theme":"night","canvas":[960,400],"row":"shop","children":[
              {"column":"first","state":"hover","children":[{"text":"label","value":"First"}]},
              {"column":"firstextra","children":[{"text":"label","value":"Second"}]}]}
            """;
        var dir = Directory.CreateDirectory(Full("current")).FullName;
        var current = Path.Combine(dir, "shop.design.json");
        File.WriteAllText(Previous, design);
        File.WriteAllText(current, design);
        var theme = DesignCatalog.Night.Replace("\"column\":{\"background\":\"surface.canvas\"",
            "\"column.hover\":{\"background\":\"ink.muted\"},\"column\":{\"background\":\"ink.muted\"");
        File.WriteAllText(Full("night.theme.json"), theme);
        var result = Service.Run(Pair with { Source = current }).Report;
        Assert.Equal("incomplete", result.Verdict);
        Assert.Equal("shop.firstextra.label", Assert.Single(result.Resolved, f => f.Rule == "contrast").Target);
        Assert.Contains(result.Findings, f => f.Rule == "state" && f.Target == "shop.first");
    }

    [InspectionFact]
    public void ChildRolesNeedTheirOwnStateAndPolicyEvenWhenTheParentFallsBack()
    {
        const string design = """
            {"version":1,"theme":"night","canvas":[960,400],"row":"shop","children":[
              {"column":"first","state":"hover","children":[{"text":"label","value":"First"}]},
              {"column":"firstextra","children":[{"text":"label","value":"Second"}]}]}
            """;
        const string label = "shop.first.label";
        var dir = Directory.CreateDirectory(Full("current")).FullName;
        var current = Path.Combine(dir, "shop.design.json");
        var changed = design.Replace("\"First\"", "\"First\",\"color\":\"ink.muted\"");
        File.WriteAllText(Previous, design);
        File.WriteAllText(current, changed);
        File.WriteAllText(Full("night.theme.json"), DesignCatalog.Night.Replace("\"column\":{\"background\":\"surface.canvas\"",
            "\"column.hover\":{\"background\":\"ink.muted\"},\"column\":{\"background\":\"ink.muted\""));
        var forward = Pair with { Source = current };
        var reverse = Pair with { Source = Previous, Compare = [current], Output = Full("reverse") };
        var regression = Service.Run(forward).Report;
        Assert.Equal("fail", regression.Verdict);
        Assert.Contains(regression.Findings, f => f.Target == "shop.first" && f.Rule == "state" && f.Incomplete);
        var color = Assert.Single(regression.Added);
        Assert.Equal((label, "color.role"), (color.Target, color.Rule));
        var contrast = Assert.Single(regression.Resolved);
        Assert.Equal(("shop.firstextra.label", "contrast"), (contrast.Target, contrast.Rule));
        var repair = Service.Run(reverse).Report;
        Assert.Equal(color, Assert.Single(repair.Resolved));
        Assert.Equal(contrast, Assert.Single(repair.Added));

        File.WriteAllText(Previous, changed);
        var focused = forward with { Target = label, Output = Full("focused") };
        Service.Run(focused);
        var row = JsonSerializer.Deserialize<JsonElement>(File.ReadAllBytes(Full("focused/index.json"))).GetProperty("cases")[0];
        Assert.Equal("color.role", Assert.Single(row.GetProperty("continuing").EnumerateArray()).GetProperty("rule").GetString());
        Assert.Empty(row.GetProperty("resolved").EnumerateArray());

        // A missing state on the label itself leaves even its fallback policy unpaired.
        File.WriteAllText(current, changed.Replace("\"First\"", "\"First\",\"state\":\"hover\""));
        Service.Run(focused with { Output = Full("fallback") });
        Assert.DoesNotContain("Continuing", File.ReadAllText(Full("fallback/index.html")));
        File.WriteAllText(Previous, design);
        Assert.Empty(Service.Run(forward with { Output = Full("unknown-current") }).Report.Added);
        Assert.Empty(Service.Run(reverse with { Output = Full("unknown-reference") }).Report.Resolved);
    }

    [InspectionFact]
    public void WaiverIsVisibleEscapedAndDistinctFromARepair()
    {
        File.WriteAllText(Previous, Long);
        var themeRevision = Service.Run(new("inspect", Source)).Report.ThemeRevision;
        var exceptions = new[] { "overflow", "ink" }.Select(rule =>
            new { design = "shop", target = Title, rule, themeRevision, reason = "<script>alert(1)</script>" });
        File.WriteAllText(Source + ".exceptions.json", JsonSerializer.Serialize(exceptions));
        var report = Service.Run(Pair with { Widths = [640] }).Report;
        Assert.Equal("pass", report.Verdict);
        Assert.Empty(report.Resolved);
        Assert.All(report.Findings, f => Assert.NotNull(f.Exception));
        var html = File.ReadAllText(Full("pairs/index.html"));
        Assert.Contains("&lt;script&gt;", html);
        Assert.DoesNotContain("<script>", html);
        Assert.DoesNotContain(_root, html);
    }

    [InspectionFact]
    public void ContrastExhaustionIsChargedAcrossCasesIndependentlyOnEachSide()
    {
        var design = DesignCatalog.Example.Replace("960,400", "960,1200");
        File.WriteAllText(Previous, design);
        File.WriteAllText(Source, design.Replace("\"Rescue\"", """{"text":"Rescue","color":"ink.muted"}"""));
        var request = Pair with { Widths = [960, 970, 980, 990, 1000] };
        var regression = Service.Run(request).Report;
        var repair = Service.Run(request with { Source = Previous, Compare = [Source], Output = Full("fixed") }).Report;
        Assert.Equal("fail", regression.Verdict);
        Assert.Equal("incomplete", repair.Verdict);
        foreach (var result in new[] { regression, repair })
        {
            Assert.Equal(4, result.Checked);
            Assert.All(result.Findings.Where(f => f.Incomplete), f => Assert.Equal("night (authored) 1000", f.Case));
            Assert.Contains(result.Findings, f => f.Target == "shop.rescue.title" && f.Actual == "probe budget exhausted");
            Assert.Contains(result.Findings, f => f.Target == "shop.rescue.title" && f.Actual == "incomplete reference: contrast");
        }
        Assert.Equal(5, regression.Added.Length);
        Assert.All(regression.Added, f => Assert.Equal("color.role", f.Rule));
        Assert.Equal(regression.Added, repair.Resolved);
    }

    [InspectionFact]
    public void InvalidInputsAndConflictingDestinationsCannotPublish()
    {
        var request = Pair;
        foreach (var invalid in new[] {
            request with { Compare = [] }, request with { Compare = [Previous, Source] },
            request with { Widths = [640, 640] }, request with { States = ["default", "default"] },
            request with { Themes = ["night", "night"] }, request with { States = ["../state"] },
            request with { Themes = ["a","b","c"], Widths = [500,600,700] },
            request with { Output = Previous, Compare = [Full("absent.design.json")] },
            request with { Output = Full("absent.design.json"), Compare = [Full("absent.design.json")] },
            request with { Output = null }, request with { Preview = true }, request with { Expected = "stale" } })
            Assert.Throws<DocumentEngineException>(() => Service.Run(invalid));
        File.WriteAllText(Source, Long.Replace("960,400", "4096,4096"));
        Assert.Throws<DocumentEngineException>(() => Service.Run(request));
        File.WriteAllText(Source, Long.Replace("960,400", "2000,2048"));
        Assert.Throws<DocumentEngineException>(() => Service.Run(request with { Widths = [2000, 2001, 2002, 2003, 2004, 2005, 2006] }));
        File.WriteAllText(Source, Long.Replace("\"title\":\"Recruitment\"", "\"icon\":\"gem\",\"title\":\"Recruitment\""));
        var png = StillImportFixture.Png(1, 1, [1, 2, 3, 255]);
        File.WriteAllBytes(Full("gem.png"), png);
        File.WriteAllText(Full("design.assets.json"), JsonSerializer.Serialize(new
        {
            gem = new { file = "gem.png", width = 1, height = 1, sha256 = new string('0', 64), provenance = "fixture" }
        }));
        Assert.Equal("IMAGE_HASH_MISMATCH", Assert.Throws<DocumentEngineException>(() => Service.Run(request)).Code);
        Assert.Empty(Directory.GetDirectories(_root));
    }

    public void Dispose()
    {
        _fonts.Dispose();
        Directory.Delete(_root, true);
    }
}
