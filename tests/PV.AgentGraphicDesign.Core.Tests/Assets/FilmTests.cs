using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using PV.AgentGraphicDesign.Core.Compiler;
using PV.AgentGraphicDesign.Core.Authoring;
using PV.AgentGraphicDesign.Core.Motion;
using PV.AgentGraphicDesign.Core.Language;
using PV.AgentGraphicDesign.Core.Rendering;
using PV.AgentGraphicDesign.Skia;
using Xunit;

namespace PV.AgentGraphicDesign.Core.Tests.Assets;

public sealed class FilmTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("agd-film-").FullName;
    private readonly SkiaTextMeasurer _fonts = new(new FontPolicy { SystemFonts = false });
    private readonly JsonObject _film;
    private string At(string file) => Path.Combine(_root, file);
    public void Dispose() { _fonts.Dispose(); Directory.Delete(_root, true); }

    private JsonNode Pin(string file, byte[] bytes)
    {
        File.WriteAllBytes(At(file), bytes);
        return new JsonObject { ["file"] = file, ["sha256"] = Convert.ToHexStringLower(SHA256.HashData(bytes)) };
    }

    public FilmTests()
    {
        var a = Pin("black.png", PaintEngine.Png(32, 32, new byte[4096], default));
        var b = Pin("white.png", PaintEngine.Png(32, 32, Enumerable.Repeat((byte)255, 4096).ToArray(), default));
        _film = JsonNode.Parse($$$"""
            {"version":1,"width":32,"height":32,"fps":30,"safe":2,"freeze":3,"moments":[0,3,5],
            "shots":[{"key":"Test","length":4,"frames":{"0":{{{a}}},"1":{{{a}}},"2":{{{a}}},"3":{{{b}}} }},
                     {"key":"test","length":2,"still":{{{a}}} }],
            "overlays":[{"key":"title","image":{{{b}}},"x":2,"y":2,"width":8,"height":8,"start":4,"length":2}]}
            """)!.AsObject();
    }

    private DesignReport Run(string? output = null, string? options = null, CancellationToken ct = default,
        string? previous = null, string? expected = null)
    {
        var source = At("test.film.json");
        File.WriteAllText(source, _film.ToJsonString());
        return new DesignService(_fonts, new SkiaRenderer()).Run(new("film", source,
            Previous: previous == null ? null : At(previous), Expected: expected,
            Output: output == null ? null : At(output), Input: options == null ? null : JsonSerializer.Deserialize<JsonElement>(options)), ct).Report;
    }

    [Fact]
    public void ResumeAfterLateFailurePreservesFullMasterAndRejectsChangedBytes()
    {
        _film["shots"]![1]!["length"] = 61;
        var frames = _film["shots"]!.AsArray();
        frames.Add(JsonNode.Parse("""{"key":"end","length":1,"frames":{}}"""));
        var checkpoints = Directory.CreateDirectory(At("pieces")).FullName;
        var input = new JsonObject { ["mode"] = "master", ["checkpoints"] = checkpoints, ["profile"] = "web" };
        Assert.Throws<DocumentEngineException>(() => Run("failed", input.ToJsonString()));
        Assert.False(Directory.Exists(At("failed")));
        Assert.False(Directory.Exists(At("pieces/part-0064")));
        string digest = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(At("pieces/part-0000/index.json"))));
        frames[2]!["frames"]!["0"] = frames[1]!["still"]!.DeepClone();
        input["resume"] = new JsonObject { ["part-0000"] = digest };
        var resumed = Run("resumed", input.ToJsonString());
        Assert.Equal(64, resumed.Counts["reused"]);
        Assert.Equal(2, resumed.Cases.Length);
        Assert.Equal(resumed.Revision, Run("cold", """{"mode":"master","profile":"web"}""").Revision);
        Assert.Contains("BT.709", File.ReadAllText(At("resumed/delivery.json")));
        File.WriteAllBytes(At("pieces/part-0000/frame-0001.png"), [0]);
        Assert.Throws<DocumentEngineException>(() => Run("tampered", input.ToJsonString()));
        Assert.False(Directory.Exists(At("tampered")));
        input["resume"]!["part-0000"] = new string('0', 64);
        Assert.Throws<DocumentEngineException>(() => Run("stale", input.ToJsonString()));
    }

    [Theory]
    [InlineData("checkpoint reads")]
    [InlineData("checkpoint writes")]
    [InlineData("film drawing pixels")]
    public void StartingAnotherPartNeverResetsTheTotal(string resource)
    {
        var budget = new DesignService.FilmBudget(resource, 7, 10);
        budget.Charge(7);
        Assert.Equal(EngineErrors.ResourceLimit, Assert.Throws<DocumentEngineException>(() => budget.Charge(1)).Code);
        budget.Begin();
        Assert.Equal(3, budget.Available);
        budget.Charge(3);
        budget.Begin();
        Assert.Equal(EngineErrors.ResourceLimit, Assert.Throws<DocumentEngineException>(() => budget.Charge(1)).Code);
    }

    [Fact]
    public void TrackEnvelopeUsesAbsoluteSamplesAfterShotSyncAndSlice()
    {
        var pulse = new byte[44 + 6400];
        Convert.FromHexString("524946462419000057415645666D7420100000000100010080BB000000770100020010006461746100190000").CopyTo(pulse, 0);
        for (int i = 44; i < pulse.Length; i += 2)
            System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(pulse.AsSpan(i), 16000);
        var sound = Pin("pulse.wav", pulse);
        _film["mix"] = true;
        _film["tracks"] = JsonNode.Parse("""{"music":{"gain":0,"envelope":[{"frame":4,"gain":0},{"frame":5,"gain":1000}]}}""");
        _film["audio"] = JsonNode.Parse($$$"""[{"key":"musicCue","track":"music","shot":"test","start":0,"sound":{{{sound}}}}]""");
        Run("bus", """{"mode":"master"}""");
        var bytes = File.ReadAllBytes(At("bus/audio.wav"));
        Assert.Equal(0, BitConverter.ToInt16(bytes, 44 + 12800));
        Assert.Equal(8000, BitConverter.ToInt16(bytes, 44 + 14400));
        Run("sliceBus", """{"mode":"frames","start":5}""");
        Assert.Equal(bytes[(44 + 16000)..], File.ReadAllBytes(At("sliceBus/audio.wav"))[44..]);
        _film["audio"]![0]!["track"] = "absent";
        Assert.Throws<DocumentEngineException>(() => Run());
    }

    [Theory]
    [InlineData("particles")]
    [InlineData("ring")]
    [InlineData("sweep")]
    [InlineData("glow")]
    [InlineData("title")]
    public void GeneratedArtIsRepeatableAndAffectsOnlyItsInterval(string kind)
    {
        _film["width"] = 320;
        _film["height"] = 180;
        var overlay = _film["overlays"]![0]!.AsObject();
        overlay.Remove("image");
        overlay["width"] = 160;
        overlay["height"] = 84;
        overlay["graphic"] = new JsonObject { ["kind"] = kind, ["size"] = 24 };
        if (kind == "title") overlay["graphic"]!["text"] = "Gold";
        overlay["anchor"] = JsonNode.Parse("""{"shot":"test","x":16,"y":16}""");
        const string mode = """{"mode":"frames"}""";
        var first = Run("one", mode);
        Run("sliceGraphic", """{"mode":"frames","start":5}""");
        Assert.Equal(File.ReadAllBytes(At("one/frame-0005.png")), File.ReadAllBytes(At("sliceGraphic/frame-0005.png")));
        Assert.NotEqual(File.ReadAllBytes(At("one/frame-0005.png")), File.ReadAllBytes(At("one/frame-0000.png")));
        overlay["anchor"]!["x"] = 18;
        var second = Run("shift", mode, previous: "one", expected: first.Revision);
        Assert.Equal(4, second.Counts["reused"]);
        Assert.Equal(second.Revision, Run("shiftCold", mode).Revision);
        overlay["anchor"]!["x"] = 32;
        Assert.Throws<DocumentEngineException>(() => Run("outside", mode));
    }

    [Fact]
    public void AnchorValidationIsIndependentOfStoryboardSelection()
    {
        var overlay = _film["overlays"]![0]!.AsObject();
        overlay.Remove("image");
        overlay["graphic"] = JsonNode.Parse("""{"kind":"ring"}""");
        overlay["anchor"] = JsonNode.Parse("""{"shot":"test","x":32,"y":16}""");
        _film["moments"] = new JsonArray(0);
        Assert.Throws<DocumentEngineException>(() => Run());
        Assert.Throws<DocumentEngineException>(() => Run("board"));
        Assert.False(Directory.Exists(At("board")));
        File.Delete(At("black.png"));
        Assert.Equal("incomplete", Run().Verdict);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(4, 2)]
    public void TitleFitIncludesOverhangingInkAndDecoration(int outline, int bevel)
    {
        IPresentationRenderer renderer = new SkiaRenderer();
        var title = new FilmGraphic("title", Text: "j", Size: 256, Outline: outline, Bevel: bevel);
        int width = 70 + 2 * (outline + bevel);
        Assert.Throws<DocumentEngineException>(() => renderer.Graphic(title, width, 340, 0, 1, default));
        var fit = renderer.Graphic(title, width + 20, 340, 0, 1, default);
        var large = renderer.Graphic(title, width + 60, 340, 0, 1, default);
        for (int y = 0; y < fit.Height; y++)
            Assert.True(fit.Pixels.Span.Slice(y * fit.Width * 4, fit.Width * 4).SequenceEqual(
                large.Pixels.Span.Slice((y * large.Width + 20) * 4, fit.Width * 4)));
    }

    [Fact]
    public void SharedTitleOnlyInvalidatesUsersOfChangedDefault()
    {
        _film["width"] = 320;
        _film["height"] = 180;
        _film["artwork"] = JsonNode.Parse("""{"head":{"graphic":{"kind":"title","size":20,"text":"First"}}}""");
        _film["overlays"] = JsonNode.Parse("""
            [{"key":"A","use":"head","start":0,"length":2,"x":2,"y":2,"width":200,"height":80},
             {"key":"B","use":"head","text":"Second","start":3,"length":3,"x":2,"y":2,"width":200,"height":80}]
            """);
        Run("board");
        var uses = JsonNode.Parse(File.ReadAllBytes(At("board/index.json")))!["artworkUses"]!.AsArray();
        Assert.Equal(["A", "B"], uses.Select(o => o!["key"]!.GetValue<string>()));
        Assert.All(uses, u => Assert.Equal("head", u!["use"]!.GetValue<string>()));
        const string mode = """{"mode":"master"}""";
        var first = Run("first", mode);
        _film["artwork"]!["head"]!["graphic"]!["text"] = "Updated";
        var updated = Run("edit", mode, previous: "first", expected: first.Revision);
        Assert.Equal(4, updated.Counts["reused"]);
        Assert.Equal(Run("cold", mode).Revision, updated.Revision);
        var options = new JsonObject
        {
            ["mode"] = "assess",
            ["decoded"] = At("cold"),
            ["view"] = JsonNode.Parse("""{"width":160,"samples":[0,2,4]}""")
        };
        var report = Run("analysis", options.ToJsonString(), previous: "edit", expected: updated.Revision);
        Assert.Equal("pass", report.Verdict);
        Assert.Equal(2, report.Counts["smallViewTitle"]);
        Assert.Equal(2, report.Counts["fastViewTitle"]);
        var rows = JsonNode.Parse(File.ReadAllBytes(At("analysis/assessment.json")))!["view"]!["rows"]!;
        Assert.Equal(10, rows[0]!["titles"]![0]!["sizePx"]!.GetValue<double>());
        Assert.Empty(rows[1]!["titles"]!.AsArray());
        Assert.Equal(60, rows[2]!["titles"]![0]!["charactersPerSecond"]!.GetValue<double>());
    }

    [Theory]
    [InlineData("image")]
    [InlineData("frames")]
    [InlineData("graphic")]
    public void FactoringAnOverlayPreservesOrderedPixels(string kind)
    {
        var layer = _film["overlays"]![0]!.AsObject();
        var pins = _film["shots"]![0]!["frames"]!;
        if (kind != "image") layer.Remove("image");
        if (kind == "frames") layer[kind] = new JsonObject { ["0"] = pins["0"]!.DeepClone(), ["1"] = pins["3"]!.DeepClone() };
        if (kind == "graphic") layer[kind] = JsonNode.Parse("""{"kind":"sweep"}""");
        const string mode = """{"mode":"frames"}""";
        var original = Run("inline", mode);
        _film["artwork"] = new JsonObject { ["stamp"] = new JsonObject { [kind] = layer[kind]!.DeepClone() } };
        layer.Remove(kind);
        layer["use"] = "stamp";
        var warm = Run("expanded", mode, previous: "inline", expected: original.Revision);
        Assert.Equal(6, warm.Counts["reused"]);
        Assert.Equal(warm.Revision, Run("cold", mode).Revision);
        layer["text"] = "wrong";
        Assert.Throws<DocumentEngineException>(() => Run());
    }

    [Fact]
    public void SharedSequenceChargesEveryUseBeforeSlicing()
    {
        var pin = new FilmPin("a.png", new string('a', 64));
        var sequence = Enumerable.Range(0, 901).ToDictionary(i => i.ToString(System.Globalization.CultureInfo.InvariantCulture), _ => pin);
        var layer = new FilmOverlay("one", 0, 901, 0, 0, 1, 1, Use: "seq");
        var film = new Film(1, 32, 32, 30, [new("shot", 902, pin)], [0], [layer, layer with { Key = "two" }],
            Artwork: new() { ["seq"] = new(Frames: sequence) });
        var error = Assert.Throws<DocumentEngineException>(() => FilmPlan.Compile(film, new("frames", 901, 1)));
        Assert.Equal(EngineErrors.ResourceLimit, error.Code);
    }

    [Fact]
    public void InvalidDefinitionAndUnselectedReferencesAreRefused()
    {
        var overlay = _film["overlays"]![0]!.AsObject();
        _film["artwork"] = JsonNode.Parse("""{"style":{"graphic":{"kind":"title","text":""}}}""");
        void Reject()
        {
            Assert.Throws<DocumentEngineException>(() => Run("bad", """{"mode":"frames","count":1}"""));
            Assert.False(Directory.Exists(At("bad")));
        }
        overlay["use"] = "style";
        overlay["text"] = "valid";
        overlay.Remove("image");
        Reject();
        _film["artwork"]!["style"]!["graphic"]!["text"] = "valid";
        overlay["use"] = "Style";
        Reject();
        overlay["use"] = "style";
        overlay["image"] = _film["shots"]![1]!["still"]!.DeepClone();
        Reject();
        overlay.Remove("image");
        _film["artwork"]!["extra"] = _film["artwork"]!["style"]!.DeepClone();
        Reject();
    }

    [Fact]
    public void DecodedStripUsesAbsoluteFramesAreaWeightsAndLocalPercentiles()
    {
        var first = Run("master", """{"mode":"frames"}""");
        Run("copy", """{"mode":"frames"}""");
        var pixels = new byte[32 * 32 * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            byte value = i / 4 % 32 < 16 ? (byte)0 : (byte)255;
            pixels[i] = pixels[i + 1] = pixels[i + 2] = value;
            pixels[i + 3] = 255;
        }
        File.WriteAllBytes(At("copy/frame-0003.png"), PaintEngine.Png(32, 32, pixels, default));
        var options = new JsonObject
        {
            ["mode"] = "assess",
            ["decoded"] = At("copy"),
            ["start"] = 2,
            ["count"] = 2,
            ["view"] = JsonNode.Parse("""
                {"width":3,"samples":[2,3],"regions":{"left":{"x":1,"y":2,"width":7,"height":26},
                "all":{"x":0,"y":0,"width":32,"height":32}}}
                """)
        };
        var report = Run("phone", options.ToJsonString(), previous: "master", expected: first.Revision);
        Assert.Equal("fail", report.Verdict);
        Assert.Equal(1, report.Counts["loss"]);
        Assert.Equal(3, report.Counts["lowRegionContrast"]);
        var view = JsonNode.Parse(File.ReadAllBytes(At("phone/assessment.json")))!["view"]!;
        var png = File.ReadAllBytes(At("phone/view.png"));
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(png)), view["sha256"]!.GetValue<string>());
        var strip = RuntimeReview.DecodeScreenshot(png, default);
        Assert.Equal((3, 6), (strip.Width, strip.Height));
        var row = view["rows"]![1]!;
        Assert.Equal(3, row["frame"]!.GetValue<int>());
        Assert.Equal(3, row["top"]!.GetValue<int>());
        Assert.Equal(255, row["regions"]![0]!["lumaSpread"]!.GetValue<int>());
        Assert.Equal(0, row["regions"]![1]!["lumaSpread"]!.GetValue<int>());
        Assert.Equal(1, row["regions"]![1]!["projection"]!["width"]!.GetValue<int>());
        Assert.Equal(0, strip.Pixels.Span[0]);
        Assert.Equal(0, strip.Pixels.Span[36]);
        Assert.Equal(128, strip.Pixels.Span[40]);
        Assert.Equal(255, strip.Pixels.Span[44]);
    }

    [Theory]
    [InlineData("""{"width":33,"samples":[2]}""")]
    [InlineData("""{"width":1,"samples":[]}""")]
    [InlineData("""{"width":1,"samples":[2,2]}""")]
    [InlineData("""{"width":1,"samples":[3,2]}""")]
    [InlineData("""{"width":1,"samples":[1]}""")]
    [InlineData("""{"width":1,"samples":[2,3,4,5,6,7,8,9,10]}""")]
    [InlineData("""{"width":1,"samples":[2],"regions":{"x":null}}""")]
    [InlineData("""{"width":1,"samples":[2],"regions":{"x":{"x":1,"y":1,"width":2147483647,"height":2}}}""")]
    public void InvalidViewPublishesNothing(string view)
    {
        var first = Run("master", """{"mode":"frames"}""");
        var options = new JsonObject { ["mode"] = "assess", ["start"] = 2, ["decoded"] = At("copy"), ["view"] = JsonNode.Parse(view) };
        Run("copy", """{"mode":"frames"}""");
        Assert.Throws<DocumentEngineException>(() => Run("bad", options.ToJsonString(), previous: "master", expected: first.Revision));
        Assert.False(Directory.Exists(At("bad")));
    }

    [Fact]
    public void StripAtLimitTrimsOutliersAndRejectsOversizedRequests()
    {
        var source = new Film(1, 641, 641, 24, [new("shot", 8, new("a.png", new string('a', 64)))], [0]);
        var plan = FilmPlan.Compile(source, new("assess"));
        var regions = Enumerable.Range(0, 8).ToDictionary(i => $"box{i}", _ => new MatrixRegion(0, 0, 641, 641));
        var view = new FilmView(640, [0, 1, 2, 3, 4, 5, 6, 7], regions);
        var strip = new FilmStrip(plan, view);
        var pixels = Enumerable.Repeat((byte)255, 641 * 641 * 4).ToArray();
        pixels[0] = pixels[1] = pixels[2] = 0;
        var image = new RgbaImage(641, 641, pixels);
        var flags = new List<string>();
        foreach (var frame in plan.Frames) strip.Sample(frame, image, flags.Add, default);
        Assert.Equal(64, flags.Count);
        var files = new Dictionary<string, byte[]>();
        var result = JsonSerializer.SerializeToElement(strip.Finish(new SkiaRenderer(), files, default), JsonSyntax.Strict);
        Assert.Equal(4480, result.GetProperty("rows")[7].GetProperty("top").GetInt32());
        Assert.Equal(0, result.GetProperty("rows")[0].GetProperty("regions")[0].GetProperty("lumaSpread").GetInt32());
        Assert.Equal(5120, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(files["view.png"].AsSpan(20)));
        Assert.Equal(EngineErrors.ResourceLimit,
            Assert.Throws<DocumentEngineException>(() => new FilmStrip(plan, view with { Width = 641 })).Code);
        regions.Add("extra", new(0, 0, 1, 1));
        Assert.Equal(EngineErrors.ResourceLimit, Assert.Throws<DocumentEngineException>(() => new FilmStrip(plan, view)).Code);
    }

    [Fact]
    public void DecodedLossIsSeparateFromCoverageAndAdvisories()
    {
        var first = Run("master", """{"mode":"master"}""");
        Run("copy", """{"mode":"frames"}""");
        var input = new JsonObject { ["mode"] = "assess", ["decoded"] = At("copy"), ["maxError"] = 0 };
        DesignReport Assess(string output) => Run(output, input.ToJsonString(), previous: "master", expected: first.Revision);
        var pass = Assess("equal");
        Assert.Equal("pass", pass.Verdict);
        Assert.True(pass.Counts["repeat"] > 0);
        File.Copy(At("copy/frame-0000.png"), At("copy/frame-0003.png"), true);
        var loss = Assess("damaged");
        Assert.Equal("fail", loss.Verdict);
        Assert.Equal(1, loss.Counts["loss"]);
        _film["shots"]![1]!["length"] = 61;
        Assert.Equal(EngineErrors.ResourceLimit, Assert.Throws<DocumentEngineException>(() => Assess("large")).Code);
        Assert.False(Directory.Exists(At("large")));
    }

    [Fact]
    public void AnimatedArtworkInvalidatesOnlyChangedExposures()
    {
        var artwork = _film["overlays"]![0]!.AsObject();
        var pins = _film["shots"]![0]!["frames"]!;
        artwork.Remove("image");
        var frames = new JsonObject { ["0"] = pins["0"]!.DeepClone(), ["1"] = pins["3"]!.DeepClone() };
        artwork["frames"] = frames;
        const string mode = """{"mode":"frames"}""";
        var first = Run("first", mode);
        byte Pixel(int i) => RuntimeReview.DecodeScreenshot(File.ReadAllBytes(At($"first/frame-000{i}.png")), default)
            .Pixels.Span[4 * (4 * 32 + 4)];
        Assert.Equal(0, Pixel(4));
        Assert.Equal(255, Pixel(5));
        frames["1"] = pins["0"]!.DeepClone();
        var warm = Run("warm", mode, previous: "first", expected: first.Revision);
        Assert.Equal(5, warm.Counts["reused"]);
        Assert.Equal(Run("cold", mode).Revision, warm.Revision);
        frames["1"] = Pin("small.png", PaintEngine.Png(1, 1, new byte[4], default));
        Assert.Throws<DocumentEngineException>(() => Run("bad", """{"mode":"frames","count":1}"""));
        frames.Remove("1");
        Assert.Throws<DocumentEngineException>(() => Run());
        frames["01"] = pins["3"]!.DeepClone();
        Assert.Throws<DocumentEngineException>(() => Run());
    }

    [Fact]
    public void CaptionsClipBothEndsAndRebaseOnTheSelectedRange()
    {
        _film["captions"] = JsonNode.Parse("""[{"start":0,"length":3,"text":"First"},{"start":3,"length":3,"text":"Café"}]""");
        Run("review");
        Assert.Contains("captions", File.ReadAllText(At("review/index.json")));
        foreach (var mode in new[] { "frames", "avi" })
        {
            Run(mode, $$$"""{"mode":"{{{mode}}}","start":2,"count":3}""");
            Assert.Equal("WEBVTT\n\n00:00:00.000 --> 00:00:00.033\nFirst\n\n00:00:00.033 --> 00:00:00.100\nCafé\n\n",
                File.ReadAllText(At(mode + "/captions.vtt")));
        }
        var second = _film["captions"]![1]!;
        second["start"] = 2;
        Assert.Throws<DocumentEngineException>(() => Run());
        second["start"] = 3;
        foreach (var text in new[] { " ", "two\nlines", "<b>cue", "a & b", "-->", new string('x', 241) })
        {
            second["text"] = text;
            Assert.Throws<DocumentEngineException>(() => Run());
        }
    }

    [Fact]
    public void TemplatesAreBoundOnceByExactNameAndValidatedForEveryUse()
    {
        _film["templates"] = JsonNode.Parse("""{"Open":{"fadeIn":2}}""");
        var first = _film["shots"]![0]!;
        var second = _film["shots"]![1]!;
        first["template"] = "Open";
        second["template"] = "Open";
        Assert.Equal("pass", Run().Verdict);
        second["template"] = "open";
        Assert.Throws<DocumentEngineException>(() => Run());
        second["template"] = "Open";
        second["fadeOut"] = 0;
        Assert.Throws<DocumentEngineException>(() => Run());
        second.AsObject().Remove("fadeOut");
        _film["templates"]!["Open"]!["fadeIn"] = 3;
        Assert.Throws<DocumentEngineException>(() => Run());
        second.AsObject().Remove("template");
        first.AsObject().Remove("template");
        Assert.Throws<DocumentEngineException>(() => Run());
    }

    [Fact]
    public void CameraEditInvalidatesTheOutgoingBaseAndItsWipeDependency()
    {
        const string frames = """{"mode":"frames"}""";
        var first = _film["shots"]![0]!;
        first["camera"] = JsonNode.Parse("""
            {"from":{"x":0,"y":0,"width":32,"height":32},"to":{"x":0,"y":0,"width":32,"height":32},
             "via":[{"frame":2,"value":{"x":0,"y":0,"width":32,"height":32}}]}
            """);
        _film["shots"]![1]!["wipe"] = JsonNode.Parse("""{"length":2,"direction":"left"}""");
        var original = Run("first", frames);
        first["camera"]!["to"]!["width"] = 16;
        var warm = Run("warm", frames, previous: "first", expected: original.Revision);
        Assert.Equal(4, warm.Counts["reused"]);
        Assert.Equal(Run("cold", frames).Revision, warm.Revision);
        for (int i = 0; i < 6; i++)
        {
            var old = File.ReadAllBytes(At($"first/frame-000{i}.png"));
            var updated = File.ReadAllBytes(At($"warm/frame-000{i}.png"));
            Assert.Equal(i is 3 or 4, !old.SequenceEqual(updated));
        }
    }

    [Fact]
    public void IncrementalFramesMatchColdAndNeverBypassInputVerification()
    {
        const string frames = """{"mode":"frames"}""";
        var original = Run("first", frames);
        DesignReport Increment(string output, string? digest = null) =>
            Run(output, frames, previous: "first", expected: digest ?? original.Revision);
        Assert.Throws<DocumentEngineException>(() => Increment("stale", new string('0', 64)));
        Assert.Equal(6, Increment("copy").Counts["reused"]);
        _film["overlays"]![0]!["x"] = 4;
        var result = Increment("warm");
        Assert.Equal(4, result.Counts["reused"]);
        Assert.Equal(Run("cold", frames).Revision, result.Revision);
        Assert.Throws<DocumentEngineException>(() => Run("bad", frames, previous: "first"));
        Assert.Throws<DocumentEngineException>(() => Run("bad", """{"mode":"avi"}""", previous: "first", expected: original.Revision));
        Assert.Throws<DocumentEngineException>(() => Increment("first/child"));
        File.WriteAllBytes(At("first/frame-0003.png"), [0]);
        Assert.Throws<DocumentEngineException>(() => Increment("bad"));
        File.Delete(At("first/frame-0003.png"));
        File.CreateSymbolicLink(At("first/frame-0003.png"), At("copy/frame-0003.png"));
        Assert.Throws<DocumentEngineException>(() => Increment("bad"));
        File.Delete(At("first/frame-0003.png"));
        File.Copy(At("copy/frame-0003.png"), At("first/frame-0003.png"));
        File.WriteAllBytes(At("black.png"), [0]);
        Assert.Throws<DocumentEngineException>(() => Increment("bad"));
        Assert.False(Directory.Exists(At("bad")));
        Assert.Empty(Directory.GetDirectories(_root, ".agd-*"));
    }

    [Fact]
    public void TemplateErrorsIdentifyTheShotWithoutEchoingAnUncheckedName()
    {
        _film["shots"]![1]!["key"] = new string('A', 100_000);
        _film["shots"]![1]!["template"] = "missing";
        var error = Assert.Throws<DocumentEngineException>(() => Run());
        Assert.Contains("shots[1]", error.Message);
        Assert.True(error.Message.Length < 256);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AudioMayReachTheLastSampleButCannotOverrunEvenOutsideASlice(bool mix)
    {
        _film["mix"] = mix;
        var pulse = new byte[44 + 6400];
        Convert.FromHexString("524946462419000057415645666D7420100000000100010080BB000000770100020010006461746100190000").CopyTo(pulse, 0);
        pulse[^2] = 0x7e;
        var cue = new JsonObject { ["key"] = "end", ["start"] = 4, ["sound"] = Pin("pulse.wav", pulse) };
        _film["audio"] = new JsonArray(cue);
        const string frames = """{"mode":"frames"}""";
        const string slice = """{"mode":"frames","start":0,"count":1}""";
        Run("exact", frames);
        var wav = File.ReadAllBytes(At("exact/audio.wav"));
        Assert.Equal(44 + 6 * 3200, wav.Length);
        Assert.Equal(0x7e, wav[^2]);
        Run("before", slice);
        Assert.All(File.ReadAllBytes(At("before/audio.wav"))[44..], b => Assert.Equal(0, b));
        // Extend the same valid WAV by exactly one PCM16 sample.
        Array.Resize(ref pulse, pulse.Length + 2);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(pulse.AsSpan(4), pulse.Length - 8);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(pulse.AsSpan(40), pulse.Length - 44);
        cue["sound"] = Pin("long.wav", pulse);
        foreach (var options in new[] { frames, slice })
        {
            var error = Assert.Throws<DocumentEngineException>(() => Run("overrun", options));
            Assert.Contains("overruns", error.Message);
            Assert.False(Directory.Exists(At("overrun")));
            Assert.Empty(Directory.GetDirectories(_root, ".agd-*"));
        }
    }

    [Fact]
    public void MixUsesSampleEndpointsAndRejectsClippingOutsideTheSlice()
    {
        var data = new byte[44 + 6400];
        Convert.FromHexString("524946462419000057415645666D7420100000000100010080BB000000770100020010006461746100190000").CopyTo(data, 0);
        for (int i = 44; i < data.Length; i += 2)
            System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(i), -20001);
        var sound = Pin("pulse.wav", data);
        _film["audio"] = JsonNode.Parse($$$"""
            [{"key":"bed","start":1,"sound":{{{sound}}},"gain":500},
             {"key":"hit","start":1,"sound":{{{sound}}},"gain":500,"fadeIn":1,"fadeOut":1}]
            """);
        Assert.Throws<DocumentEngineException>(() => Run());
        _film["mix"] = true;
        var original = Run("audio", """{"mode":"frames"}""");
        var wave = File.ReadAllBytes(At("audio/audio.wav"));
        int Value(int sample) => BitConverter.ToInt16(wave, 44 + 2 * (1600 + sample));
        Assert.Equal(0, Value(-1));
        Assert.Equal(-10001, Value(0));
        Assert.Equal(-20002, Value(1599));
        Assert.Equal(-20002, Value(1600));
        Assert.Equal(-10001, Value(3199));
        Assert.Equal(0, Value(3200));
        _film["audio"]![1]!["gain"] = 1000;
        Assert.Equal(6, Run("mixed", """{"mode":"frames"}""", previous: "audio", expected: original.Revision).Counts["reused"]);
        Assert.NotEqual(wave, File.ReadAllBytes(At("mixed/audio.wav")));
        _film["audio"]![1]!["gain"] = 2000;
        Assert.Throws<DocumentEngineException>(() => Run("bad", """{"mode":"frames","start":4}"""));
        _film["audio"]![1]!["gain"] = 10;
        _film["audio"]![1]!["fadeIn"] = int.MaxValue;
        Assert.Throws<DocumentEngineException>(() => Run());
    }

    [Fact]
    public void CameraAndOverlayKeysUseLocalCurvesAndExactEndpoints()
    {
        var box = new MatrixRegion(0, 0, 10, 10);
        var camera = new FilmCamera(box, box, [new(4, box with { X = 16 })], "smoothstep");
        var shot = new FilmShot("pan", 7, Camera: camera);
        var layer = new FilmOverlay("label", 10, 7, 0, 0, 2, 2, Opacity: 0,
            To: new(0, 0, 0), Via: [new(4, new(16, 8, 200))], Curve: "easeOut");
        FilmFrame Frame(int i) => new(i + 10, shot, i, null);
        Assert.Equal([0, 3, 8, 14, 16, 8, 0], Enumerable.Range(0, 7).Select(i => Frame(i).Crop(32, 32).X));
        Assert.Equal(new FilmPosition(7, 4, 88), Frame(1).Position(layer));
        Assert.Equal(new FilmPosition(16, 8, 200), Frame(4).Position(layer));
        Assert.Equal(new FilmPosition(4, 2, 50), Frame(5).Position(layer with { Curve = "easeOut" }));
        Assert.Equal(1, Frame(1).Position(layer with { Curve = "easeIn" }).X);
        Assert.Throws<DocumentEngineException>(() => Frame(0).Crop(20, 20));
    }

    [Fact]
    public void MissingWipeBaseKeepsIncomingSourceFindingsAndNamesTheDependency()
    {
        var first = _film["shots"]![0]!.AsObject();
        var frames = first["frames"]!.DeepClone();
        first.Remove("frames");
        first["still"] = frames["0"]!.DeepClone();
        first["still"]!["file"] = "missing.png";
        first["length"] = 1;
        var next = _film["shots"]![1]!.AsObject();
        next.Remove("still");
        next["frames"] = frames;
        next["length"] = 4;
        next["wipe"] = JsonNode.Parse("""{"length":4,"direction":"right"}""");
        _film.Remove("overlays");
        _film["moments"] = new JsonArray(0, 1, 2, 3, 4);

        var result = Run("review");
        Assert.Equal("incomplete", result.Verdict);
        Assert.Equal(4, result.Checked);
        var rows = JsonNode.Parse(File.ReadAllText(At("review/index.json")))!["frames"]!;
        var cases = JsonSerializer.SerializeToNode(result.Cases, JsonSyntax.Strict)!.AsArray();
        string[] statuses = ["missing", "frame", "duplicate", "freeze", "abrupt"];
        for (int i = 0; i < statuses.Length; i++)
        {
            Assert.Equal(1, result.Counts[statuses[i]]);
            Assert.Equal(statuses[i], rows[i]!["status"]!.GetValue<string>());
            Assert.Equal(i is 1 or 2 or 3 ? 0 : (int?)null, rows[i]!["missingPriorFrame"]?.GetValue<int>());
            Assert.True(JsonNode.DeepEquals(rows[i], cases.Single(c => c!["frame"]!.GetValue<int>() == i)));
            Assert.Equal(i == 4, File.Exists(At($"review/frame-000{i}.png")));
        }
        Assert.Contains("freeze (wipe needs #0)", File.ReadAllText(At("review/index.html")));
        Assert.Throws<DocumentEngineException>(() => Run("gap", """{"mode":"frames","start":2,"count":1}"""));
        Assert.False(Directory.Exists(At("gap")));
    }

    [Theory]
    [InlineData("right", 0, 255)]
    [InlineData("left", 255, 0)]
    public void WipeUsesFrozenBaseAndChecksDependenciesInSlices(string direction, int left, int right)
    {
        var shot = _film["shots"]![1]!;
        shot["length"] = 3;
        shot["wipe"] = new JsonObject { ["length"] = 3, ["direction"] = direction };
        const string slice = """{"mode":"frames","start":5,"count":1}""";
        Run("full", """{"mode":"frames"}""");
        Run("slice", slice);
        Run("board");
        var frame = File.ReadAllBytes(At("full/frame-0005.png"));
        Assert.Equal(frame, File.ReadAllBytes(At("slice/frame-0005.png")));
        var pixels = RuntimeReview.DecodeScreenshot(frame, default).Pixels.ToArray();
        Assert.Equal(left, pixels[0]);
        Assert.Equal(right, pixels[31 * 4]);
        Assert.Equal(255, pixels[(4 * 32 + 4) * 4]);
        File.Delete(At("white.png"));
        _film.Remove("overlays");
        Assert.Equal("incomplete", Run("review").Verdict);
        Assert.Throws<DocumentEngineException>(() => Run("gap", slice));
        Assert.False(Directory.Exists(At("gap")));
        Assert.Equal(1, Run("last", """{"mode":"frames","start":6}""").Checked);
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(2, 2)]
    [InlineData(2, 1)]
    [InlineData(1, 3)]
    public void RejectsUnorderedKeysBeforeSlicing(int a, int b)
    {
        var box = new MatrixRegion(0, 0, 10, 10);
        _film["shots"]![0]!["camera"] = JsonSerializer.SerializeToNode(new FilmCamera(box, box, [new(a, box), new(b, box)]), JsonSyntax.Strict);
        Assert.Throws<DocumentEngineException>(() => Run("bad", """{"mode":"frames","start":4}"""));
    }

    [Fact]
    public void ChronologicalEvidenceSeparatesHoldsAndGaps()
    {
        var result = Run("review");
        Assert.Equal("pass", result.Verdict);
        Assert.Equal(1, result.Counts["duplicate"]);
        Assert.Equal(1, result.Counts["freeze"]);
        Assert.Equal(1, result.Counts["abrupt"]);
        Assert.Equal(2, result.Counts["hold"]);
        Assert.Contains("5/30", File.ReadAllText(At("review/index.html")));
        Assert.True(File.Exists(At("review/board.png")));
        Assert.Equal(result.Revision, Run("copy").Revision);
        _film["shots"]![0]!["frames"]!.AsObject().Remove("2");
        Assert.Equal("incomplete", Run("gap").Verdict);
        Assert.True(File.Exists(At("gap/index.json")));
        Assert.Throws<DocumentEngineException>(() => Run("gap"));
    }

    [Fact]
    public void MastersAndMoviesPreserveOrderAndRejectLateHoles()
    {
        const string avi = """{"mode":"avi"}""";
        const string frames = """{"mode":"frames"}""";
        Assert.Equal(6, Run("master", frames).Checked);
        var movie = Run("movie", avi);
        Assert.Contains("lossy", movie.ArtisticReview);
        var data = File.ReadAllBytes(At("movie/movie.avi"));
        Assert.True(data.AsSpan(0, 4).SequenceEqual("RIFF"u8));
        Assert.Equal(data.Length - 8, BitConverter.ToInt32(data, 4));
        Assert.Equal(6, BitConverter.ToInt32(data, 48));
        Assert.Equal(movie.Revision, Run("again", avi).Revision);
        _film["shots"]![0]!["frames"]!.AsObject().Remove("3");
        Assert.Throws<DocumentEngineException>(() => Run("gap", avi));
        Assert.Throws<DocumentEngineException>(() => Run("gap", frames));
        Assert.False(Directory.Exists(At("gap")));
        Assert.Empty(Directory.GetDirectories(_root, ".agd-*"));
    }

    [Fact]
    public void CameraAndTitleMoveIndependentlyAndRangesKeepAbsoluteTiming()
    {
        var pixels = new byte[4096];
        for (int i = 0; i < 1024; i++)
        {
            pixels[i * 4 + (i % 32 < 16 ? 0 : 1)] = 255;
            pixels[i * 4 + 3] = 255;
        }
        var shot = _film["shots"]![1]!;
        shot["still"] = Pin("split.png", PaintEngine.Png(32, 32, pixels, default));
        shot["camera"] = JsonNode.Parse("""
            {"from":{"x":0,"y":0,"width":16,"height":16},"to":{"x":16,"y":0,"width":16,"height":16}}
            """);
        _film["overlays"]![0]!["to"] = JsonNode.Parse("""{"x":22,"y":22,"opacity":255}""");
        _film["audio"] = new JsonArray(new JsonObject
        {
            ["key"] = "ping",
            ["start"] = 4,
            ["sound"] = Pin("cue.wav", Convert.FromHexString("524946462600000057415645666D7420100000000100010080BB0000007701000200100064617461020000003412"))
        });
        Run("full", """{"mode":"frames"}""");
        Run("part", """{"mode":"frames","start":4,"count":2}""");
        byte[] Frame(int i)
        {
            var file = $"frame-000{i}.png";
            var master = File.ReadAllBytes(At("full/" + file));
            Assert.Equal(master, File.ReadAllBytes(At("part/" + file)));
            return RuntimeReview.DecodeScreenshot(master, default).Pixels.ToArray();
        }
        var first = Frame(4);
        var last = Frame(5);
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, first[..4]);
        Assert.Equal(new byte[] { 0, 255, 0, 255 }, last[..4]);
        Assert.Equal(255, first[4 * (32 * 4 + 4) + 2]);
        Assert.Equal(0, last[4 * (32 * 4 + 4) + 2]);
        Assert.Equal(255, last[4 * (32 * 24 + 24) + 2]);
        var pcm = File.ReadAllBytes(At("part/audio.wav"))[44..];
        Assert.Equal(6400, pcm.Length);
        Assert.Equal(0x1234, BitConverter.ToInt16(pcm));
        Assert.Equal(pcm, File.ReadAllBytes(At("full/audio.wav"))[(44 + 12800)..]);
        Run("slice", """{"mode":"avi","start":4,"count":2}""");
        var movie = File.ReadAllBytes(At("slice/movie.avi"));
        Assert.Equal(2, BitConverter.ToInt32(movie, 56));
        var index = movie.Length - 64;
        var baseOffset = movie.AsSpan().IndexOf("movi"u8);
        for (int i = 0; i < 4; i++)
        {
            var entry = index + 16 * i;
            var chunk = baseOffset + BitConverter.ToInt32(movie, entry + 8);
            Assert.True(movie.AsSpan(chunk, 4).SequenceEqual(i % 2 == 0 ? "00dc"u8 : "01wb"u8));
            Assert.Equal(BitConverter.ToInt32(movie, entry + 12), BitConverter.ToInt32(movie, chunk + 4));
            if (i % 2 == 1) Assert.True(movie.AsSpan(chunk + 8, 3200).SequenceEqual(pcm.AsSpan(i / 2 * 3200, 3200)));
        }
        var duplicate = _film["audio"]![0]!.DeepClone();
        duplicate["key"] = "other";
        _film["audio"]!.AsArray().Add(duplicate);
        Assert.Throws<DocumentEngineException>(() => Run("bad", """{"mode":"avi"}"""));
        _film["audio"] = null;
        shot["camera"]!["to"]!["x"] = 17;
        Assert.Throws<DocumentEngineException>(() => Run("bad"));
        Assert.False(Directory.Exists(At("bad")));
    }

    [Fact]
    public void ProductionValidatesTheSelectedRangeAndUsesInclusiveFadeEndpoints()
    {
        var shot = _film["shots"]![0]!;
        shot["frames"]!.AsObject().Remove("0");
        var white = shot["frames"]!["3"]!;
        shot["frames"]!["1"] = white.DeepClone();
        shot["frames"]!["2"] = white.DeepClone();
        shot["fadeOut"] = 3;
        const string slice = """{"mode":"frames","start":1,"count":3}""";
        Run("ok", slice);
        byte Value(int i) => RuntimeReview.DecodeScreenshot(File.ReadAllBytes(At($"ok/frame-000{i}.png")), default).Pixels.Span[0];
        Assert.Equal(255, Value(1));
        Assert.InRange(Value(2), (byte)126, (byte)128);
        Assert.Equal(0, Value(3));
        Assert.Throws<DocumentEngineException>(() => Run("bad", """{"mode":"avi","start":3,"count":4}"""));
        shot["fadeIn"] = 2;
        Assert.Throws<DocumentEngineException>(() => Run("bad", slice));
        shot["fadeIn"] = 0;
        shot["frames"]!["2"] = Pin("small.png", PaintEngine.Png(2, 2, new byte[16], default));
        Assert.Throws<DocumentEngineException>(() => Run("bad", slice));
        Assert.Throws<DocumentEngineException>(() => Run("bad"));
        shot["frames"]!["2"]!["sha256"] = "invalid";
        Assert.Throws<DocumentEngineException>(() => Run("bad", slice));
        Assert.False(Directory.Exists(At("bad")));
    }

    [Fact]
    public void RefuseExcessiveSidesAndMalformedAudioBeforeRendering()
    {
        var title = _film["overlays"]![0]!;
        var original = title["image"]!.DeepClone();
        title["image"] = Pin("wide.png", PaintEngine.Png(4097, 1, new byte[4097 * 4], default));
        Assert.Throws<DocumentEngineException>(() => Run("bad", """{"mode":"avi"}"""));
        title["image"] = original;
        var cue = new JsonObject { ["key"] = "hit", ["start"] = 0, ["sound"] = Pin("hit.wav", new byte[44]) };
        _film["audio"] = new JsonArray(cue);
        Assert.Throws<DocumentEngineException>(() => Run("bad", """{"mode":"frames"}"""));
        Assert.Empty(Directory.GetDirectories(_root));
    }

    [Fact]
    public void MissingFootageCannotMaskAnImpossibleCamera()
    {
        var first = _film["shots"]![0]!;
        first["frames"] = new JsonObject();
        first["camera"] = JsonNode.Parse("""
            {"from":{"x":0,"y":0,"width":0,"height":16},"to":{"x":0,"y":0,"width":16,"height":16}}
            """);
        var camera = first["camera"]!;
        void Reject()
        {
            Assert.Throws<DocumentEngineException>(() => Run("bad"));
            Assert.Throws<DocumentEngineException>(() => Run("bad", """{"mode":"frames","start":4}"""));
            Assert.Empty(Directory.GetDirectories(_root));
        }
        Reject();
        camera["from"]!["width"] = 4096;
        camera["to"]!["height"] = 2161;
        Reject();
        camera["to"]!["height"] = 16;
        camera["to"]!["x"] = int.MaxValue;
        Reject();
        camera["to"]!["x"] = -1;
        Reject();
        camera["to"]!["x"] = 0;
        camera["from"]!["width"] = 16;
        Assert.Equal("incomplete", Run("gap").Verdict);
        Assert.True(File.Exists(At("gap/board.png")));
        Assert.Equal(2, Run("last", """{"mode":"frames","start":4}""").Checked);
    }

    [Fact]
    public void OpaqueRgbIsReservedForScreenshotComparison()
    {
        var rgb = Artifacts.PngRgbaVerifierTests.Screenshot(1, 1, Convert.FromHexString("789c63f8ffff3f0005fe02fe"));
        Assert.Equal(255, RuntimeReview.DecodeScreenshot(rgb, default).Pixels.Span[3]);
        var shot = _film["shots"]![1]!;
        var still = shot["still"]!.DeepClone();
        var pin = Pin("rgb.png", rgb);
        void Reject()
        {
            Assert.Throws<DocumentEngineException>(() => Run("bad"));
            Assert.Throws<DocumentEngineException>(() => Run("bad", """{"mode":"frames"}"""));
            Assert.Throws<DocumentEngineException>(() => Run("bad", """{"mode":"avi"}"""));
            Assert.Empty(Directory.GetDirectories(_root));
        }
        shot["still"] = pin.DeepClone();
        Reject();
        shot["still"] = still;
        _film["overlays"]![0]!["image"] = pin;
        Reject();
    }

    [Fact]
    public void AviBufferCoversLowRatePcmChunks()
    {
        _film["fps"] = 1;
        _film["audio"] = new JsonArray(new JsonObject
        {
            ["key"] = "ping",
            ["start"] = 0,
            ["sound"] = Pin("cue.wav", Convert.FromHexString("524946462600000057415645666D7420100000000100010080BB0000007701000200100064617461020000003412"))
        });
        Run("slow", """{"mode":"avi","count":1}""");
        var bytes = File.ReadAllBytes(At("slow/movie.avi"));
        var size = BitConverter.ToInt32(bytes, bytes.AsSpan().IndexOf("01wb"u8) + 4);
        Assert.Equal(96000, size);
        Assert.True(BitConverter.ToInt32(bytes, 60) >= size);
    }

    [Fact]
    public void FilmBudgetsNameTheResourceLimit()
    {
        void Limit(int maximum)
        {
            var error = Assert.Throws<DocumentEngineException>(() => Run("bad"));
            Assert.Equal(EngineErrors.ResourceLimit, error.Code);
            Assert.Contains($"maximum {maximum}", error.Message);
        }
        _film["width"] = 1921;
        Limit(1920);
        _film["width"] = 1920;
        _film["height"] = 1081;
        Limit(1920 * 1080);
        _film["height"] = 1080;
        _film["shots"]![1]!["length"] = 1797;
        Limit(1800);
        _film["moments"] = JsonSerializer.SerializeToNode(Enumerable.Range(0, 33));
        Limit(32);
        _film["moments"] = new JsonArray(0);
        var shots = _film["shots"]!.AsArray();
        while (shots.Count < 65) shots.Add(shots[0]!.DeepClone());
        Limit(64);
        Assert.Empty(Directory.GetDirectories(_root));
    }

    [Fact]
    public void BoundsAndUnsafeBindingsLeaveNothing()
    {
        var title = _film["overlays"]![0]!;
        title["x"] = 1;
        Assert.Throws<DocumentEngineException>(() => Run("bad"));
        title["x"] = 2;
        _film["shots"]![1]!["length"] = 1800;
        Assert.Throws<DocumentEngineException>(() => Run("bad"));
        _film["shots"]![1]!["length"] = 2;
        Assert.Throws<OperationCanceledException>(() => Run("bad", ct: new CancellationToken(true)));
        title["image"]!["file"] = "black.png";
        Assert.Throws<DocumentEngineException>(() => Run("bad"));
        title["image"]!["file"] = "../white.png";
        Assert.Throws<DocumentEngineException>(() => Run("bad"));
        Assert.Empty(Directory.GetDirectories(_root));
    }
}
