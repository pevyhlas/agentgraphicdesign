using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using PV.AgentGraphicDesign.Core.Compiler;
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
