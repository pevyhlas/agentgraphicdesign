using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PV.AgentGraphicDesign.Core;
using PV.AgentGraphicDesign.Core.Compiler;
using PV.AgentGraphicDesign.Core.Language;
using PV.AgentGraphicDesign.Core.Persistence;
using PV.AgentGraphicDesign.Core.Rendering;
using PV.AgentGraphicDesign.Core.Serialization;
using Xunit;

namespace PV.AgentGraphicDesign.Skia.Tests;

public sealed class SemanticDesignTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("agd-design-").FullName;
    private readonly SkiaTextMeasurer _fonts = new(new FontPolicy { SystemFonts = false });
    private string Source => Path.Combine(_root, "shop.design.json");
    private string ThemeFile => Path.Combine(_root, "night.theme.json");
    private DesignService Service => new(_fonts, new SkiaRenderer(), sheets: new SkiaContactSheetRenderer());
    private DesignReport Check() => Service.Run(new("check", Source)).Report;

    public SemanticDesignTests() => File.WriteAllText(Source, DesignCatalog.Example);

    [Fact]
    public void DefinitionImpactOverridesAndGuardedEditsRetainInstanceKeys()
    {
        var source = DesignCatalog.Example.Replace("\"row\":", """
            "components":{"notice":{"defaults":{"gap":"space.sm"},"variants":{"quiet":{"titleColor":"ink.muted"}}}},"row":
            """).Replace("\"card\":", "\"use\":\"notice\",\"card\":")
            .Replace("\"title\":\"Recruit\"", "\"variant\":\"quiet\",\"title\":\"Recruit\"");
        File.WriteAllText(Source, source);
        var first = Service.Run(new("uses", Source, "components.notice"));
        Assert.Equal(3, first.Report.Map.Length);
        var change = new DesignRequest("preview", Source, Expected: first.Report.Revision, Edits:
            [new("components.notice", new(Defaults: new(Gap: "space.md")))]);
        var preview = Service.Run(change);
        Assert.Equal(4, preview.Report.Changed.Length);
        Assert.Equal(source, File.ReadAllText(Source));
        Service.Run(change with { Action = "edit" });
        Assert.Equal(source.Replace("\"defaults\":{\"gap\":\"space.sm\"}", "\"defaults\":{\"gap\":\"space.md\"}"), File.ReadAllText(Source));
        var next = Service.Run(new("uses", Source, "components.notice"));
        Assert.Equal(first.Report.Map.Select(m => m.Id), next.Report.Map.Select(m => m.Id));
        Assert.Contains(next.Report.Findings, f => f.Target == "shop.recruit.title" && f.Rule == "color.role" &&
            f.Source == "/components/notice/variants/quiet/titleColor");
        Assert.Contains(next.Report.Findings, f => f.Target == "shop.rescue" && f.Rule == "gap.role" &&
            f.Source == "/components/notice/defaults/gap");
        Assert.Throws<DocumentEngineException>(() => Service.Run(change));
    }

    [Fact]
    public void MaskedDefaultsAndUnusedVariantsAreCheckedBeforeSaving()
    {
        var source = DesignCatalog.Example.Replace("\"row\":", """
            "components":{"offer":{"defaults":{"gap":"space.sm"},"variants":{"quiet":{"bodyType":"type.body"}}}},"row":
            """).Replace("\"card\":", "\"use\":\"offer\",\"gap\":\"space.sm\",\"card\":");
        File.WriteAllText(Source, source);
        var revision = Check().Revision;
        var request = new DesignRequest("edit", Source, Expected: revision,
            Edits: [new("components.offer", new(Defaults: new(Gap: "ink.primary")))]);
        Assert.Contains("/components/offer/defaults/gap", Assert.Throws<DocumentEngineException>(() => Service.Run(request)).Message);
        Assert.Equal(source, File.ReadAllText(Source));
        File.WriteAllText(Source, source.Replace("type.body", "space.sm"));
        Assert.Contains("/variants/quiet/bodyType", Assert.Throws<DocumentEngineException>(() => Check()).Message);
    }

    [Fact]
    public void ImplicitZeroSpacingMatchesExplicitZeroButReportsNonzeroDrift()
    {
        var source = DesignCatalog.Example.Replace("\"row\":", "\"components\":{\"offer\":{\"defaults\":{}}},\"row\":")
            .Replace("\"card\":", "\"use\":\"offer\",\"card\":");
        var reference = Path.Combine(_root, "other.design.json");
        File.WriteAllText(ThemeFile, DesignCatalog.Night.Replace("\"space.sm\":12", "\"space.none\":0,\"space.sm\":12")
            .Replace(",\"padding\":\"space.md\",\"gap\":\"space.sm\",\"radius\":\"space.sm\"", ""));
        File.WriteAllText(Source, source);
        const string style = """{"gap":"space.none","padding":"space.none","radius":"space.none"}""";
        File.WriteAllText(reference, source.Replace("{}", style));
        var review = new DesignRequest("review", Source, Compare: [reference]);
        Assert.Equal("pass", Service.Run(review).Report.Verdict);
        File.WriteAllText(reference, source.Replace("{}", style.Replace("space.none", "space.sm")));
        var drift = Service.Run(review).Report.Counts;
        foreach (var rule in new[] { "reference.gap", "reference.padding", "reference.radius" })
            Assert.Equal(3, drift[rule]);
    }

    [Theory]
    [InlineData("{\"defaults\":{\"gap\":null}}")]
    [InlineData("{\"defaults\":{},\"variants\":null}")]
    [InlineData("{\"defaults\":{},\"variants\":{\"unused\":{\"bodyType\":null}}}")]
    public void ExplicitNullComponentFieldsCannotBeSaved(string definition)
    {
        var target = Path.Combine(_root, "null.design.json");
        var source = DesignCatalog.Example.Replace("\"row\":", "\"components\":{\"offer\":" + definition + "},\"row\":");
        var request = new DesignRequest("create", target, Input: JsonSerializer.Deserialize<JsonElement>(source));
        Assert.Throws<JsonException>(() => Service.Run(request));
        Assert.False(File.Exists(target));
    }

    [Fact]
    public void EquivalentColorAndTypeSpellingsMatchTheReference()
    {
        var other = Path.Combine(_root, "other.design.json");
        File.WriteAllText(other, DesignCatalog.Example.Replace("night", "other"));
        File.WriteAllText(Path.Combine(_root, "other.theme.json"), DesignCatalog.Night.Replace("night", "other")
            .Replace("#F9FAFB", "#f9fafb").Replace("\"weight\":700", "\"weight\":700,\"lineHeight\":1.3"));
        Assert.Equal("pass", Service.Run(new("review", Source, Compare: [other])).Report.Verdict);
    }

    [Fact]
    public void ReuseMatchesColdEvaluationAndRechecksDependencies()
    {
        var service = new DesignService(_fonts, new SkiaRenderer(), reuse: new DesignReuse());
        var request = new DesignRequest("preview", Source, "shop.rescue.title");
        var first = service.Run(request);
        var again = service.Run(request);
        Assert.Equal(1, again.Report.ReusedEvaluations);
        Assert.True(again.Report.ReusedPreview);
        Assert.Equal(first.Thumbnail, again.Thumbnail);
        Assert.Equal(Service.Run(request).Thumbnail, again.Thumbnail);
        var edit = request with { Expected = first.Report.Revision, Edits = [new("shop.rescue.title", new(Text: "New"))] };
        var warm = service.Run(edit);
        var cold = Service.Run(edit);
        Assert.True(warm.Report.ReusedLayouts > 0);
        Assert.Equal(cold.Report.NativeSha256, warm.Report.NativeSha256);
        Assert.Equal(cold.Report.Findings, warm.Report.Findings);
        Assert.Equal(cold.Thumbnail, warm.Thumbnail);
        File.WriteAllText(ThemeFile, DesignCatalog.Night.Replace("#F9FAFB", "#101828"));
        var changed = service.Run(request);
        Assert.False(changed.Report.ReusedPreview);
        Assert.Equal(0, changed.Report.ReusedEvaluations);
        Assert.Equal(Service.Run(request).Report.Findings, changed.Report.Findings);
        Assert.Throws<DocumentEngineException>(() => service.Run(edit));
    }

    [Fact]
    public void ReferenceReviewDistinguishesLayoutAndTypeFromArtisticJudgment()
    {
        var baseline = Path.Combine(_root, "approved.design.json");
        File.WriteAllText(baseline, DesignCatalog.Example);
        File.WriteAllText(Source, DesignCatalog.Example.Replace("space.md", "space.sm")
            .Replace("\"Rescue\"", """{"text":"Rescue","type":"type.body"}"""));
        var review = Service.Run(new("review", Source, "shop.rescue.title", Compare: [baseline], Preview: true));
        Assert.Contains(review.Report.Findings, f => f.Rule == "reference.bounds");
        Assert.Contains(review.Report.Findings, f => f.Rule == "reference.type");
        Assert.Contains(review.Report.Findings, f => f.Rule == "hierarchy" && f.Incomplete);
        Assert.NotNull(review.Thumbnail);
        Assert.NotNull(review.Report.ArtisticReview);
    }

    private static JsonElement Sample(string name) => JsonSerializer.SerializeToElement(DesignCatalog.Guide).GetProperty(name);

    [Fact]
    public void FrameEditPreservesOtherBytesAndExportCannotOccupySourceLock()
    {
        var file = Path.Combine(_root, "clean.sprite.json");
        var text = JsonSerializer.Serialize(Sample("sprite"), new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(file, text);
        Assert.Throws<DocumentEngineException>(() => Service.Run(new("export", file, Output: file + ".lock")));
        Assert.False(Directory.Exists(file + ".lock"));
        if (LinuxX64)
        {
            var revision = Service.Run(new("inspect", file)).Report.Revision;
            var edit = JsonSerializer.Deserialize<JsonElement>("""
                [{"target":"idle.b","frame":{"key":"b","cel":"bright","ticks":14,"pivot":[24,24]}}]
                """);
            Service.Run(new("edit", file, Expected: revision, Input: edit));
            var frame = JsonSerializer.Deserialize<JsonElement>(text).GetProperty("clips")[0].GetProperty("frames")[1];
            Assert.Equal(text.Replace(frame.GetRawText(), edit[0].GetProperty("frame").GetRawText()), File.ReadAllText(file));
        }
    }

    [Fact]
    public void LinkedCelsRetimingOnionAndVerifiedSheetSurviveReopen()
    {
        var file = Path.Combine(_root, "pulse.sprite.json");
        var create = new DesignRequest("create", file, Input: Sample("sprite"));
        if (LinuxX64) ExerciseTimeline(file, create);
        else
        {
            Assert.Throws<DocumentEngineException>(() => Service.Run(create));
            Assert.False(File.Exists(file));
        }
    }

    private static bool LinuxX64 => OperatingSystem.IsLinux() &&
        System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.X64;

    private void ExerciseTimeline(string file, DesignRequest create)
    {
        var first = Service.Run(create);
        var input = JsonSerializer.Deserialize<JsonElement>("""
            [{"target":"dim.glow","layer":{"key":"glow","shape":"ellipse","rect":[9,12,24,24],"color":"#20C997FF"}},
             {"target":"idle.b","frame":{"key":"b","cel":"bright","ticks":14,"pivot":[24,24],"sockets":{"hand":[8,4]}}}]
            """);
        var request = new DesignRequest("preview", file, Expected: first.Report.Revision, Input: input);
        var preview = Service.Run(request);
        var frames = JsonSerializer.SerializeToElement(preview.Report.Cases[0], JsonSerializerOptions.Web).GetProperty("timeline");
        Assert.Equal(29, frames[2].GetProperty("tick").GetInt32());
        Assert.True(frames[0].GetProperty("pixelsChanged").GetInt32() > 0);
        Assert.Equal(frames[0].GetProperty("pixelsChanged").GetInt32(), frames[2].GetProperty("pixelsChanged").GetInt32());
        Assert.Equal(0, frames[1].GetProperty("pixelsChanged").GetInt32());
        var saved = Service.Run(request with { Action = "edit" });
        Assert.NotEqual(first.Report.Revision, saved.Report.Revision);
        Assert.Throws<DocumentEngineException>(() => Service.Run(request));
        Assert.NotEqual(Service.Run(new("preview", file, "idle.c")).Thumbnail, Service.Run(new("onion", file, "idle.c")).Thumbnail);
        var output = Path.Combine(_root, "bundle");
        Service.Run(new("export", file, Output: output));
        Assert.Equal(preview.Thumbnail, File.ReadAllBytes(Path.Combine(output, "sheet.png")));
        Assert.Equal(2, Directory.GetFiles(Path.Combine(output, "payload"), "*.png").Length);
        Assert.Throws<DocumentEngineException>(() => Service.Run(new("export", file, Output: output)));
    }

    [Fact]
    public void IndependentPaintLayersRespectSelectionsAndNativeCompositing()
    {
        var file = Path.Combine(_root, "art.art.json");
        var input = JsonSerializer.Deserialize<JsonElement>("""
            {"version":1,"key":"badge","width":4,"height":4,"layers":[
            {"key":"base","shape":"rect","rect":[0,0,4,4],"color":"#000000FF"},
            {"key":"stamp","shape":"brush","rect":[0,0,1,1],"points":[[0,0],[1,1]],"filter":"invert",
             "color":"#000000FF","selection":[1,1,1,1],"opacity":0.5}]}
            """);
        var create = new DesignRequest("create", file, Input: input, Preview: true);
        if (LinuxX64) ExerciseLayers(file, create);
        else
        {
            Assert.Throws<DocumentEngineException>(() => Service.Run(create));
            Assert.False(File.Exists(file));
        }
    }

    private void ExerciseLayers(string file, DesignRequest create)
    {
        var result = Service.Run(create);
        using var bitmap = SkiaSharp.SKBitmap.Decode(result.Thumbnail!);
        Assert.Equal(0, bitmap.GetPixel(0, 0).Red);
        Assert.Equal(188, bitmap.GetPixel(1, 1).Red);
        Service.Run(new("export", file, Output: Path.Combine(_root, "still")));
        Assert.True(File.Exists(Path.Combine(_root, "still", "payload", "artifact.json")));
    }

    [Theory]
    [InlineData("\"ticks\":15", "\"ticks\":1.5")]
    [InlineData("\"ticks\":15", "\"ticks\":0")]
    [InlineData("\"cel\":\"dim\"", "\"cel\":\"absent\"")]
    [InlineData("\"key\":\"c\"", "\"key\":\"a\"")]
    [InlineData("\"width\":48", "\"width\":8192")]
    public void InvalidTimelineCannotPublish(string from, string to)
    {
        var file = Path.Combine(_root, "invalid.sprite.json");
        var input = JsonSerializer.Deserialize<JsonElement>(Sample("sprite").GetRawText().Replace(from, to));
        var error = Record.Exception(() => Service.Run(new("create", file, Input: input)));
        Assert.True(error is JsonException or DocumentEngineException);
        Assert.False(File.Exists(file));
    }
    public void Dispose()
    {
        _fonts.Dispose();
        Directory.Delete(_root, true);
    }

    [Fact]
    public void DetachedSnapshotsShareIdentityAndReopenByPath()
    {
        var first = Path.Combine(_root, "before.agd.json");
        var second = Path.Combine(_root, "after.agd.json");
        Service.Run(new("export", Source, Output: first));
        Service.Run(new("edit", Source, Expected: Check().Revision, Edits: [new("shop.rescue.title", new(Text: "changed"))]));
        Service.Run(new("export", Source, Output: second));
        var before = File.ReadAllText(first);
        var after = File.ReadAllText(second);
        Assert.Contains("Rescue", before);
        Assert.Contains("changed", after);
        var id = DocumentSerializer.Deserialize(before)!.Id;
        Assert.Equal(id, DocumentSerializer.Deserialize(after)!.Id);
        var store = new FileDocumentStore(_root);
        Assert.Equal(EngineErrors.InvalidProperty, Assert.Throws<DocumentEngineException>(() => store.Load(id)).Code);
    }

    [Fact]
    public void MisspelledSlotCannotDeclareAState()
    {
        File.WriteAllText(ThemeFile, DesignCatalog.Night.Replace("\"card.title\":",
            "\"card.titel.active\":{\"type\":\"type.heading\",\"color\":\"ink.muted\"},\"card.title\":"));
        var error = Assert.Throws<DocumentEngineException>(() => Service.Run(new("test", Source, States: ["active"])));
        Assert.Contains("card.titel.active", error.Message);
        File.Delete(ThemeFile);
        var result = Service.Run(new("test", Source, States: ["title"])).Report;
        Assert.Equal("incomplete", result.Verdict);
        Assert.All(result.Findings, f => Assert.Equal("state", f.Rule));
    }

    [Fact]
    public void RepeatedLargeImageLeavesTextUnmeasuredAndPreservesCases()
    {
        using var bitmap = new SkiaSharp.SKBitmap(1024, 1024);
        bitmap.Erase(SkiaSharp.SKColors.Transparent);
        bitmap.SetPixel(512, 512, SkiaSharp.SKColors.White);
        using var encoded = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        // Keep only the critical chunks; Skia adds ancillary metadata outside the still profile.
        var bytes = encoded.ToArray();
        using var buffer = new MemoryStream();
        buffer.Write(bytes, 0, 8);
        for (var i = 8; i < bytes.Length;)
        {
            var length = 12 + System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(i));
            if ((bytes[i + 4] & 32) == 0) buffer.Write(bytes, i, length);
            i += length;
        }
        var png = buffer.ToArray();
        File.WriteAllBytes(Path.Combine(_root, "art.png"), png);
        var asset = new Artwork("art.png", Convert.ToHexStringLower(SHA256.HashData(png)), 1024, 1024, "test generator", 1);
        File.WriteAllText(Path.Combine(_root, "design.assets.json"),
            JsonSerializer.Serialize(new Dictionary<string, Artwork> { ["shield"] = asset }, JsonSerializerOptions.Web));
        var source = JsonNode.Parse(DesignCatalog.Example)!;
        source["children"] = new JsonArray(Enumerable.Range(0, 5)
            .Select(i => new JsonObject { ["card"] = $"c{i}", ["title"] = "Title", ["icon"] = "shield" }).ToArray());
        File.WriteAllText(Source, source.ToJsonString());
        Assert.Equal("incomplete", Service.Run(new("inspect", Source)).Report.Verdict);
        var matrix = Service.Run(new("test", Source, Widths: [900, 960])).Report;
        Assert.Equal("incomplete", matrix.Verdict);
        Assert.Equal(2, matrix.Cases.Length);
        Assert.Equal(10, matrix.Total - matrix.Checked);
        Assert.All(matrix.Findings, f => Assert.True(f.Incomplete && f.Rule == "contrast"));
    }

    [Fact]
    public void ReopenPreviewSaveAndCompileUseTheSameTree()
    {
        var first = Service.Run(new("inspect", Source, "shop.rescue.title"));
        Assert.Equal("pass", first.Report.Verdict);
        var title = Assert.Single(first.Report.Map);
        Assert.Contains("type.heading", title.Uses);
        var edit = new DesignRequest("preview", Source, Expected: first.Report.Revision,
            Edits: [new(title.Target, new(Text: "Záchrana \"party\""))], Preview: true);
        var preview = Service.Run(edit);
        Assert.False(preview.Report.Saved);
        Assert.Equal(DesignCatalog.Example, File.ReadAllText(Source));
        var committed = Service.Run(edit with { Action = "edit" });
        Assert.True(committed.Report.Saved);
        Assert.True(committed.Report.ReusedMeasurements > 0);
        Assert.Equal(DesignCatalog.Example.Replace("\"Rescue\"", JsonSerializer.Serialize("Záchrana \"party\"")), File.ReadAllText(Source));
        var after = Service.Run(new("inspect", Source, title.Target, Preview: true));
        Assert.Equal(Assert.Single(after.Report.Map).Id, title.Id);
        Assert.Equal(committed.Report.NativeSha256, after.Report.NativeSha256);
        Assert.Equal(preview.Thumbnail, after.Thumbnail);
        Assert.Equal(3, Service.Run(new("uses", Source, "type.heading")).Report.Map.Length);
        Assert.Throws<DocumentEngineException>(() => Service.Run(edit with { Action = "edit" }));
        var output = Path.Combine(_root, "snapshot.agd.json");
        Service.Run(new("export", Source, Output: output));
        Assert.Equal(after.Report.NativeSha256, Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(output))));
        Assert.NotNull(DocumentSerializer.Deserialize(File.ReadAllText(output)));
        Assert.Throws<DocumentEngineException>(() => Service.Run(new("export", Source, Output: output)));
    }

    [Fact]
    public void AlternateParserCanLowerDirectlyWithoutEngineChanges()
    {
        var model = new JsonSyntax().Parse(Encoding.UTF8.GetBytes(DesignCatalog.Example));
        var compiler = new DesignService(_fonts, new SkiaRenderer(), syntax: new FixedSyntax(model));
        var expected = Check().NativeSha256;
        File.WriteAllText(Source, "another syntax");
        Assert.Equal(expected, compiler.Run(new("check", Source)).Report.NativeSha256);
    }

    private sealed class FixedSyntax(Design tree) : IDesignSyntax
    {
        public Design Parse(byte[] source) => tree;
        public byte[] Edit(byte[] source, Design design, IReadOnlyList<DesignEdit> edits) => throw new NotSupportedException();
    }

    [Fact]
    public void ReorderDoesNotChangeIdentityOrConfuseDuplicateLabels()
    {
        var prior = Service.Run(new("inspect", Source, "shop.rescue.title")).Report;
        var doc = JsonNode.Parse(DesignCatalog.Example)!;
        var cards = doc["children"]!.AsArray();
        var moved = cards[1]!;
        cards.RemoveAt(1);
        moved["title"] = "Council";
        cards.Add(moved);
        File.WriteAllText(Source, doc.ToJsonString());
        var changed = Assert.Single(Service.Run(new("inspect", Source, "shop.rescue.title")).Report.Map);
        Assert.Equal(prior.Map[0].Id, changed.Id);
        Assert.NotEqual(prior.Map[0].Bounds, changed.Bounds);
        Assert.Equal("/children/2/title", changed.Source);
    }

    [Theory]
    [InlineData("\"version\":1", "\"version\":1,\"version\":1")]
    [InlineData("\"version\":1", "\"version\":2")]
    [InlineData("\"rescue\"", "\"recruit\"")]
    [InlineData("\"rescue\"", "\"rescue.bad\"")]
    [InlineData("\"row\"", "\"fontSzie\":36,\"row\"")]
    [InlineData("960", "4097")]
    [InlineData("\"gap\":\"space.md\"", "\"gap\":12")]
    public void MalformedSourceRefused(string from, string to)
    {
        var input = DesignCatalog.Example.Replace(from, to);
        File.WriteAllText(Source, input);
        Assert.Throws<JsonException>(() => Check());
        Assert.Equal(input, File.ReadAllText(Source));
    }

    [Fact]
    public void SourceEditsAreAtomicAcrossSlotsAndDependencies()
    {
        var revision = Check().Revision;
        var edit = new DesignRequest("edit", Source, Expected: revision, Edits:
            [new("shop.rescue.title", new(Text: "temporary")), new("shop.Rescue.title", new(Text: "never"))]);
        Assert.Throws<JsonException>(() => Service.Run(edit));
        File.WriteAllText(ThemeFile, DesignCatalog.Night.Replace("#F9FAFB", "#FFFFFF"));
        Assert.Throws<DocumentEngineException>(() => Service.Run(edit with { Edits = [edit.Edits![0]] }));
        Assert.Equal(DesignCatalog.Example, File.ReadAllText(Source));
        File.WriteAllText(ThemeFile, DesignCatalog.Night.Replace("#F9FAFB", "{ink.primary}"));
        Assert.Throws<DocumentEngineException>(() => Check());
    }

    [Fact]
    public void EqualRgbDoesNotExcuseRoleDriftAndExceptionsExpire()
    {
        File.WriteAllText(ThemeFile, DesignCatalog.Night.Replace("#CBD5E1", "#F9FAFB"));
        var first = Check();
        const string target = "shop.rescue.title";
        var change = Service.Run(new("edit", Source, Expected: first.Revision, Edits: [new(target, new(Color: "ink.muted"))]));
        Assert.Equal("fail", change.Report.Verdict);
        Assert.Equal("color.role", Assert.Single(change.Report.Added).Rule);
        File.WriteAllText(Source + ".exceptions.json", JsonSerializer.Serialize(new[]
            { new ThemeException("shop", target, "color.role", first.ThemeRevision, "Review control") }, JsonSerializerOptions.Web));
        Assert.Equal("pass", Check().Verdict);
        File.WriteAllText(ThemeFile, DesignCatalog.Night);
        Assert.Contains(Check().Findings, f => f.Rule == "exception");
        File.Delete(Source + ".exceptions.json");
        var restored = Service.Run(new("edit", Source, Expected: Check().Revision, Edits: [new(target, new(Inherit: true))]));
        Assert.Equal("pass", restored.Report.Verdict);
        Assert.Single(restored.Report.Resolved);
    }

    [Fact]
    public void LayoutContrastAndMissingFontsHaveDistinctFindings()
    {
        File.WriteAllText(ThemeFile, DesignCatalog.Night.Replace("Inter", "MissingFont"));
        Assert.Equal("incomplete", Check().Verdict);
        File.WriteAllText(Source, DesignCatalog.Example.Replace("space.md", "space.sm").Replace("Rescue", new string('M', 180)));
        File.WriteAllText(ThemeFile, DesignCatalog.Night.Replace("#F9FAFB", "#222222"));
        var report = Check();
        Assert.Equal("fail", report.Verdict);
        Assert.Contains(report.Findings, f => f.Rule == "gap.role");
        Assert.Contains(report.Findings, f => f.Rule == "overflow");
        Assert.Contains(report.Findings, f => f.Rule == "contrast");
        File.WriteAllText(Path.Combine(_root, "day.theme.json"), DesignCatalog.Night.Replace("night", "day"));
        var matrix = Service.Run(new("test", Source, Widths: [600, 960], Themes: ["day", "night"]));
        Assert.Equal(4, matrix.Report.Cases.Length);
        Assert.Equal("fail", matrix.Report.Verdict);
    }

    [Fact]
    public void ExpandedSourceRetainsBytesAroundTokens()
    {
        const string slot = """{ "color" : "ink.primary",  "text": "Res\u0063ue" }""";
        var source = DesignCatalog.Example.Replace("\"Rescue\"", slot);
        File.WriteAllText(Source, source);
        var first = Service.Run(new("edit", Source, Expected: Check().Revision,
            Edits: [new("shop.rescue.title", new(Color: "ink.muted"))]));
        Assert.Equal(source.Replace("ink.primary", "ink.muted"), File.ReadAllText(Source));
        Assert.Equal("/children/1/title/color", Assert.Single(first.Report.Findings).Source);
        const string plain = """{ "text" : "old" }""";
        source = DesignCatalog.Example.Replace("\"Rescue\"", plain);
        File.WriteAllText(Source, source);
        Service.Run(new("edit", Source, Expected: Check().Revision, Edits: [new("shop.rescue.title", new(Text: "new"))]));
        Assert.Equal(source.Replace("old", "new"), File.ReadAllText(Source));
    }

    [Fact]
    public void DetectClippedDescendersAndUnknownAuthoredStates()
    {
        File.WriteAllText(ThemeFile, DesignCatalog.Night.Replace("\"weight\":700", "\"weight\":700,\"lineHeight\":1"));
        File.WriteAllText(Source, """{"version":1,"theme":"night","canvas":[128,22],"text":"t","value":"gypq","type":"type.heading"}""");
        Assert.Contains(Check().Findings, f => f.Rule == "ink" && !f.Incomplete);
        File.WriteAllText(Source, DesignCatalog.Example.Replace("\"shop\"", "\"shop\",\"state\":\"unknown\""));
        var result = Service.Run(new("test", Source, Widths: [960])).Report;
        Assert.Equal("incomplete", result.Verdict);
        Assert.Contains(result.Findings, f => f.Rule == "state" && f.Incomplete);
        File.WriteAllText(Source, DesignCatalog.Example.Replace("960", "1"));
        Assert.Equal("pass", Service.Run(new("test", Source, Widths: [960])).Report.Verdict);
        var cases = Service.Run(new("test", Source, Widths: [1, 960], States: ["default"])).Report;
        Assert.Equal(2, cases.Cases.Length);
        Assert.Contains(cases.Findings, f => f.Rule == "layout" && f.Case == "night default 1");
    }

    [Fact]
    public void ActualFaceAndIdenticalInkProduceFailures()
    {
        File.WriteAllText(ThemeFile, DesignCatalog.Night.Replace("\"weight\":700", "\"weight\":500").Replace("#F9FAFB", "#101828"));
        var result = Check();
        Assert.Contains(result.Findings, f => f.Rule == "font.weight" && f.Actual == "400" && !f.Incomplete);
        Assert.Contains(result.Findings, f => f.Rule == "contrast" && f.Actual == "1.00" && !f.Incomplete);
    }

    [Fact]
    public void OnlyRequestedCasesContributeToTheMatrixVerdict()
    {
        var theme = DesignCatalog.Night.Replace("#F9FAFB", "#101828").Replace("\"card.title\":",
            "\"card.title.active\":{\"type\":\"type.heading\",\"color\":\"ink.muted\"},\"card.title\":");
        File.WriteAllText(ThemeFile, theme);
        Assert.Equal("fail", Check().Verdict);
        var result = Service.Run(new("test", Source, States: ["active"], Widths: [960, 860]));
        Assert.Equal("pass", result.Report.Verdict);
        var cases = JsonSerializer.SerializeToElement(result.Report.Cases, JsonSerializerOptions.Web);
        Assert.Equal(860, cases[0].GetProperty("width").GetInt32());
        Assert.All(cases.EnumerateArray(), c =>
        {
            Assert.Equal("active", c.GetProperty("state").GetString());
            Assert.Equal("pass", c.GetProperty("status").GetString());
            Assert.Equal(10, c.GetProperty("checkedSlots").GetInt32());
        });
    }

    [Fact]
    public void OversizeAndFailedWritesLeaveSourceIntact()
    {
        var doc = JsonNode.Parse(DesignCatalog.Example)!;
        doc["children"] = new JsonArray(Enumerable.Range(0, 43)
            .Select(i => JsonNode.Parse($"{{\"card\":\"c{i}\",\"title\":\"a\",\"body\":\"b\"}}")).ToArray());
        Assert.Throws<JsonException>(() => new JsonSyntax().Parse(Encoding.UTF8.GetBytes(doc.ToJsonString())));
        var revision = Check().Revision;
        Directory.CreateDirectory(Source + ".lock");
        Assert.NotNull(Record.Exception(() => Service.Run(new("edit", Source, Expected: revision,
            Edits: [new("shop.rescue.title", new(Text: "uncommitted"))]))));
        Assert.Equal(DesignCatalog.Example, File.ReadAllText(Source));
    }

    [Fact]
    public void CrossDesignReviewShowsDriftAndTheContactSheet()
    {
        var second = Path.Combine(_root, "other.design.json");
        File.WriteAllText(second, DesignCatalog.Example.Replace("shop", "other").Replace("space.md", "space.sm"));
        var result = Service.Run(new("check", Source, Preview: true, Compare: [second]));
        Assert.Equal("fail", result.Report.Verdict);
        Assert.Equal(2, result.Report.Cases.Length);
        Assert.NotEmpty(result.Thumbnail!);
        Assert.Throws<DocumentEngineException>(() => Service.Run(new("check", Source, Compare: [Source])));
    }

    [Fact]
    public void WrappedTitlesReflowTheBodyAndPreviewKeepsTheOriginalRevision()
    {
        var prior = Check();
        var result = Service.Run(new("preview", Source, Expected: prior.Revision,
            Edits: [new("shop.rescue.title", new(Text: "The long way home with the rescued party"))]));
        Assert.Contains("shop.rescue.body", result.Report.Reflowed);
        Assert.Equal(prior.Revision, result.Report.Revision);
    }

    [Fact]
    public void IndependentPngNeedsAReviewedPinAndNoProducerRuntime()
    {
        // Independently encoded 32x32 opaque white RGBA8, only IHDR/IDAT/IEND.
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAACAAAAAgCAYAAABzenr0AAAAKUlEQVR4nO3OIQEAAAACIP+f1hkWWEB6FgEBAQEBAQEBAQEBAQEBgXdgl/rw4unIZ5cAAAAASUVORK5CYII=");
        var path = Path.Combine(_root, "art.png");
        File.WriteAllBytes(path, png);
        File.WriteAllText(Source, DesignCatalog.Example.Replace("\"Rescue\"", "\"Rescue\",\"icon\":\"icons.shield\""));
        var asset = new Artwork("art.png", Convert.ToHexStringLower(SHA256.HashData(png)), 32, 32, "test generator", 1);
        File.WriteAllText(Path.Combine(_root, "design.assets.json"),
            JsonSerializer.Serialize(new Dictionary<string, Artwork> { ["icons.shield"] = asset }, JsonSerializerOptions.Web));
        Assert.Contains(Check().Findings, f => f.Rule == "framing" && f.Target == "shop.rescue.icon");
        var initial = Service.Run(new("preview", Source));
        var replacement = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAACAAAAAgCAYAAABzenr0AAAAL0lEQVR4nO3OsREAAAgCMfZfWt0Ci/xBn+RDc2scAAAAAAAAAAAAAAAAAOAPoNkCLtUBYqOwLEUAAAAASUVORK5CYII=");
        File.WriteAllBytes(path, replacement);
        Assert.Throws<DocumentEngineException>(() => Check());
        var updated = asset with { Sha256 = Convert.ToHexStringLower(SHA256.HashData(replacement)), Provenance = "second generator" };
        File.WriteAllText(Path.Combine(_root, "design.assets.json"),
            JsonSerializer.Serialize(new Dictionary<string, Artwork> { ["icons.shield"] = updated }, JsonSerializerOptions.Web));
        var after = Service.Run(new("preview", Source));
        Assert.Equal("pass", after.Report.Verdict);
        Assert.NotEqual(initial.Report.Revision, after.Report.Revision);
        Assert.NotEqual(initial.Thumbnail, after.Thumbnail);
        Assert.Throws<DocumentEngineException>(() => Service.Run(new("edit", Source, Expected: initial.Report.Revision,
            Edits: [new("shop.rescue.title", new(Text: "stale"))])));
    }
}
