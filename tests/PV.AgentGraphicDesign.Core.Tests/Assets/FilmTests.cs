using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using PV.AgentGraphicDesign.Core.Compiler;
using PV.AgentGraphicDesign.Core.Authoring;
using PV.AgentGraphicDesign.Core.Motion;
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

    private DesignReport Run(string? output = null, string? options = null, CancellationToken ct = default)
    {
        var source = At("test.film.json");
        File.WriteAllText(source, _film.ToJsonString());
        return new DesignService(_fonts, new SkiaRenderer()).Run(new("film", source,
            Output: output == null ? null : At(output), Input: options == null ? null : JsonSerializer.Deserialize<JsonElement>(options)), ct).Report;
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
