using System.Text.Json;
using PV.AgentGraphicDesign.Core.Compiler;
using PV.AgentGraphicDesign.Core.Language;
using PV.AgentGraphicDesign.Core.Motion;
using Xunit;

namespace PV.AgentGraphicDesign.Core.Tests.Artifacts;

public sealed class SharedIllustrationTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("agd-illustration-");
    private string FileName => Path.Combine(_root.FullName, "signal.sprite.json");
    private static bool Native => OperatingSystem.IsLinux() &&
        System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.X64;
    private static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value, JsonSyntax.Strict);
    private static Sprite Example => Json(DesignCatalog.Topic("motion")).GetProperty("sprite").Deserialize<Sprite>(JsonSyntax.Strict)!;
    private static DesignResult Run(DesignRequest request) => MotionService.Run(request, Path.GetFullPath, default);
    private static JsonElement Details(DesignResult result) => Json(result.Report.Cases[0]);

    [Fact]
    public void PlacementCompositesUnderPaintBeforeClippedOrderedAdjustments()
    {
        var source = new Illustration(1, "mark", 3, 1, [new("red", "rect", [1, 0, 2, 1], "#FF000080")]);
        var pixels = PaintEngine.Draw(source, default);
        var cel = new Illustration(1, "active", 3, 2, [new("blue", "rect", [0, 1, 1, 1], "#0000FF80")],
            new("mark", [-1, 1]), [new("region", [-1, 1, 2, 1], "invert"), new("gray", [0, 1, 1, 1], "grayscale"),
                new("off", [0, 1, 3, 1], "invert", false), new("blank", [2, 0, 4, 2], "invert")]);
        var actual = PaintEngine.Draw(cel, default, _ => (source, pixels));
        // The native linear composite is [156,0,213,192]; invert then grayscale gives 206.
        Assert.Equal(new byte[] { 206, 206, 206, 192, 255, 0, 0, 128, 0, 0, 0, 0 }, actual[12..]);
        Assert.Equal(new byte[12], actual[..12]);
        Assert.Equal(new byte[] { 0, 0, 0, 0, 255, 0, 0, 128, 255, 0, 0, 128 }, pixels);
        var away = cel with { Layers = [], Base = new("mark", [2048, -2048]) };
        Assert.Equal(new byte[24], PaintEngine.Draw(away, default, _ => (source, pixels)));
        Assert.Throws<OperationCanceledException>(() => PaintEngine.Draw(source, new CancellationToken(true)));
    }

    [Fact]
    public void HiddenAdjustmentsAndPlacementsChargeFullAreaAtTheBoundary()
    {
        var cel = new Illustration(1, "cel", 100, 200, [], new("mark", [-2048, 0]),
            [new("off", [0, 0, 1, 1], "invert", false)]);
        long budget = 40000;
        PaintEngine.Check(cel, ref budget, ["mark"]);
        Assert.Equal(0, budget);
        budget = 39999;
        Assert.Equal(EngineErrors.ResourceLimit,
            Assert.Throws<DocumentEngineException>(() => PaintEngine.Check(cel, ref budget, ["mark"])).Code);
        budget = 19999;
        Assert.Equal(EngineErrors.ResourceLimit,
            Assert.Throws<DocumentEngineException>(() => PaintEngine.Check(cel, ref budget, ["mark"])).Code);
        budget = 32_000_000;
        var layers = Enumerable.Range(0, 16).Select(i => new Paint($"p{i}", "rect", [0, 0, 1, 1], "#000000FF")).ToArray();
        PaintEngine.Check(cel with { Layers = layers[..15] }, ref budget, ["mark"]);
        Assert.Throws<DocumentEngineException>(() => PaintEngine.Check(cel with { Layers = layers }, ref budget, ["mark"]));
        Assert.Throws<DocumentEngineException>(() => PaintEngine.Check(cel, ref budget));
    }

    [Fact]
    public void GuardedStillEditReportsAggregatePixelExhaustionBeforeSaving()
    {
        var file = Path.Combine(_root.FullName, "budget.art.json");
        var layers = Enumerable.Range(0, 15).Select(i => new Paint($"p{i}", "rect", [0, 0, 1, 1], "#112233FF")).ToArray();
        var steps = Enumerable.Range(0, 16).Select(i => new Adjustment($"s{i}", [0, 0, 1, 1], "invert", false)).ToArray();
        var art = new Illustration(1, "mark", 1024, 1024, layers, Adjustments: steps[..15]);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(art, JsonSyntax.Strict);
        File.WriteAllBytes(file, bytes);
        var heavy = layers.Select(layer => layer with { Rect = [0, 0, 2048, 2048] }).ToArray();
        foreach (var next in new[] { art with { Adjustments = steps }, art with { Layers = heavy } })
        {
            var input = Json(new[] { new RevisionEdit("mark", Cel: next) });
            var error = Assert.Throws<DocumentEngineException>(() =>
                Run(new("edit", file, Expected: DesignCompiler.Hash(bytes), Input: input)));
            if (Native)
            {
                Assert.Equal(EngineErrors.ResourceLimit, error.Code);
                Assert.Contains("32000000", error.Message);
            }
            Assert.Equal(bytes, File.ReadAllBytes(file));
        }
    }

    [Fact]
    public void UnselectedOversizedSheetReportsItsOwnLimitBeforeCreation()
    {
        var model = Example;
        var clip = model.Clips[0];
        var frames = Enumerable.Range(0, 5).Select(i => clip.Frames[0] with { Key = $"f{i}" }).ToArray();
        var oversized = model with
        {
            Cels = model.Cels.Select(a => a with { Width = 1024, Height = 1024 }).ToArray(),
            Clips = [clip, clip with { Key = "other", Frames = frames }]
        };
        var error = Assert.Throws<DocumentEngineException>(() => Run(new("create", FileName, "idle.a", Input: Json(oversized))));
        if (Native)
        {
            Assert.Equal(EngineErrors.ResourceLimit, error.Code);
            Assert.Contains("4194304", error.Message);
        }
        Assert.False(File.Exists(FileName));
    }

    [Fact]
    public void GuardedAdjustmentAcceptsExactly256KiBAndRefusesOneMoreByte()
    {
        var file = Path.Combine(_root.FullName, "edge.art.json");
        const string source = """
            {"version":1,"key":"mark","width":1,"height":1,
             "layers":[{"key":"ink","shape":"rect","rect":[0,0,1,1],"color":"#010203FF"}],
             "adjustments":[{"key":"edge","rect":[0,0,1,1],"filter":"invert"}]}
            """;
        var batch = JsonSerializer.Deserialize<JsonElement>("""
            [{"target":"mark.adjustments.edge","adjustment":{"key":"edge","rect":[0,0,1,1],"filter":"grayscale"}}]
            """);
        // The replacement grows the ASCII source by three bytes, preserving its whitespace.
        foreach (var size in new[] { 262144, 262145 })
        {
            var original = source.PadRight(size - 3);
            File.WriteAllText(file, original);
            var edit = new DesignRequest("edit", file, Expected: DesignCompiler.Hash(File.ReadAllBytes(file)), Input: batch);
            if (!Native)
            {
                Assert.Throws<DocumentEngineException>(() => Run(edit));
                Assert.Equal(original, File.ReadAllText(file));
            }
            else if (size == 262144)
            {
                var saved = Run(edit);
                Assert.Equal(original.Replace("invert", "grayscale"), File.ReadAllText(file));
                Assert.Equal(size, File.ReadAllBytes(file).Length);
                Assert.Equal(saved.Report.Revision, Run(new("inspect", file)).Report.Revision);
            }
            else
            {
                var error = Assert.Throws<DocumentEngineException>(() => Run(edit));
                Assert.Equal(EngineErrors.ResourceLimit, error.Code);
                Assert.Contains("256 KiB", error.Message);
                Assert.Equal(original, File.ReadAllText(file));
            }
        }
    }

    [Fact]
    public void InvalidUnusedArtworkAndUnselectedCelsNeverPublish()
    {
        var model = Example;
        var mark = model.Illustrations![0];
        var unused = mark with { Key = "unused" };
        var step = new Adjustment("off", [0, 0, 1, 1], "invert", false);
        var extra = model.Cels[0] with { Key = "other" };
        Sprite[] invalid = [
            model with { Illustrations = [] },
            model with { Illustrations = [mark, mark] },
            model with { Illustrations = [mark, unused with { Base = new("mark", [0, 0]) }] },
            model with { Illustrations = [mark, unused with { Adjustments = [step, step] }] },
            model with { Illustrations = [mark, unused with { Adjustments = [step with { Filter = "none" }] }] },
            model with { Cels = [.. model.Cels, extra with { Base = new("mark", [2049, 0]) }] },
            model with { Cels = [.. model.Cels, extra with { Adjustments = [step with { Rect = [1, 1, 0, 0] }] }] },
            model with { Cels = [.. model.Cels, extra with { Adjustments = [null!] }] },
            model with { Cels = [.. model.Cels, extra with { Base = null }] }
        ];
        foreach (var sprite in invalid)
        {
            Assert.Throws<DocumentEngineException>(() => Run(new("create", FileName, "idle.a", Input: Json(sprite))));
            Assert.False(File.Exists(FileName));
        }
    }

    [Fact]
    public void SharedEditRetainsIndependentTwinsAndListsUnselectedUses()
    {
        var model = Example;
        var mark = model.Illustrations![0];
        var clip = model.Clips[0];
        var twin = mark with { Key = "twin" };
        var frames = clip.Frames;
        var alternate = clip with { Key = "other", Frames = [frames[0], frames[1] with { Cel = "twin" }] };
        var sprite = model with { Cels = [.. model.Cels, twin], Clips = [clip, alternate] };
        var request = new DesignRequest("create", FileName, Input: Json(sprite));
        if (Native)
        {
            var created = Run(request);
            var initial = Details(created);
            Assert.Equal(["idle.a", "idle.c", "other.a"], initial.GetProperty("cels")[0].GetProperty("uses").Deserialize<string[]>()!);
            Assert.Equal("mark", initial.GetProperty("cels")[1].GetProperty("base").GetProperty("key").GetString());
            var replacement = mark with { Adjustments = [new("flip", [0, 0, 16, 16], "invert")] };
            var edit = new DesignRequest("preview", FileName, Expected: created.Report.Revision,
                Input: Json(new[] { new RevisionEdit("illustrations.mark", Illustration: replacement) }));
            var current = Details(Run(edit));
            Assert.Equal("flip", current.GetProperty("illustrations")[0].GetProperty("adjustments")[0].GetString());
            Assert.Equal([52, 52, 52], current.GetProperty("timeline").EnumerateArray().Select(f => f.GetProperty("pixelsChanged").GetInt32()));
            var result = Details(Run(edit with { Action = "edit", Target = "other" }));
            Assert.Equal([52, 0], result.GetProperty("timeline").EnumerateArray().Select(f => f.GetProperty("pixelsChanged").GetInt32()));
            Assert.Equal("STALE_DESIGN", Assert.Throws<DocumentEngineException>(() => Run(edit)).Code);
            Assert.Equal(current.GetProperty("timeline")[0].GetProperty("rgbaSha256").GetString(),
                Details(Run(new("inspect", FileName))).GetProperty("timeline")[0].GetProperty("rgbaSha256").GetString());
        }
        else Assert.Throws<DocumentEngineException>(() => Run(request));
    }

    [Fact]
    public void KeyedFrameComparisonUsesOriginalStartsAcrossReorderingAndRemoval()
    {
        var model = Example;
        var clip = model.Clips[0];
        var frames = clip.Frames;
        var request = new DesignRequest("create", FileName, Input: Json(model));
        if (Native)
        {
            var original = Run(request);
            var next = clip with
            {
                Frames = [frames[2] with { Ticks = int.MaxValue }, frames[0] with { Key = "d" },
                    frames[1] with { Pivot = [0, 0], Sockets = null, Cel = "rest" }]
            };
            var edit = new DesignRequest("preview", FileName, Expected: original.Report.Revision,
                Input: Json(new[] { new RevisionEdit("idle", Clip: next) }));
            var result = Details(Run(edit));
            Assert.Equal("a", result.GetProperty("removed")[0].GetString());
            var timeline = result.GetProperty("timeline");
            Assert.Equal(21, timeline[0].GetProperty("previousTick").GetInt64());
            Assert.False(timeline[1].TryGetProperty("previousTicks", out _));
            var single = Details(Run(edit with { Target = "idle.b" })).GetProperty("timeline")[0];
            Assert.Equal(15, single.GetProperty("previousTick").GetInt64());
            Assert.Equal(int.MaxValue + 15L, single.GetProperty("tick").GetInt64());
            Assert.Equal("active", single.GetProperty("previousCel").GetString());
            Assert.Equal([8, 8], single.GetProperty("previousPivot").Deserialize<int[]>()!);
            Assert.Equal([6, 5], single.GetProperty("previousSockets").GetProperty("tip").Deserialize<int[]>()!);
            Assert.False(single.TryGetProperty("sockets", out _));
        }
        else Assert.Throws<DocumentEngineException>(() => Run(request));
    }

    [Fact]
    public void StillAdjustmentsPreserveUnrelatedBytesAndRejectOverlapInEitherOrder()
    {
        var file = Path.Combine(_root.FullName, "art.art.json");
        const string off = """{"key":"edge","rect":[0,0,1,1],"filter":"invert","visible":false}""";
        const string on = """{"key":"edge","rect":[0,0,1,1],"filter":"invert"}""";
        var text = """
            { "version":1,"key":"mark","width":2,"height":1,
              "layers":[ {"key":"line", "shape":"rect","rect":[0,0,2,1],"color":"#010203FF"} ],
              "adjustments":[ STEP ] }
            """.Replace("STEP", off);
        File.WriteAllText(file, text);
        if (Native)
        {
            var original = Run(new("inspect", file));
            var step = """{"target":"mark.adjustments.edge","adjustment":""" + on + "}";
            var whole = """{"target":"mark","cel":""" + text + "}";
            DesignRequest Edit(string batch) => new("edit", file, Expected: original.Report.Revision,
                Input: JsonSerializer.Deserialize<JsonElement>("[" + batch + "]"));
            foreach (var invalid in new[] { step + "," + whole, whole + "," + step, step + "," + step,
                step.Replace(".edge", ".unknown"), step.Replace("\"edge\"", "\"other\"") })
            {
                Assert.Throws<DocumentEngineException>(() => Run(Edit(invalid)));
                Assert.Equal(text, File.ReadAllText(file));
            }
            var saved = Run(Edit(step));
            Assert.Equal(1, Details(saved).GetProperty("timeline")[0].GetProperty("pixelsChanged").GetInt32());
            Assert.Equal(text.Replace(off, on), File.ReadAllText(file));
        }
        else Assert.Throws<DocumentEngineException>(() => Run(new("inspect", file)));
    }

    public void Dispose() => _root.Delete(true);
}
