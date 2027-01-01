using System.Text.Json;
using Xunit;

namespace PV.AgentGraphicDesign.Cli.Tests.Commands;

public sealed class DesignCommandTests : CommandTestBase
{
    [Fact]
    public void GalleryGuideExportsEvidenceOnFailureAndNeverOverwrites()
    {
        var guide = JsonSerializer.Deserialize<JsonElement>(RunCommand("design", "guide", "gallery").Output);
        var source = guide.GetProperty("design").GetRawText();
        File.WriteAllText(Path.Combine(TestDir, "before.design.json"), source);
        File.WriteAllText(Path.Combine(TestDir, "shop.design.json"), source.Replace("Recruit", "Recruitment"));
        string[] args = ["design", "gallery", "shop.design.json", "--compare", "before.design.json",
            "--widths", "640,960", "--target", "shop.recruit", "-o", "layouts"];
        var result = RunCommand(args);
        Assert.True(result.ExitCode == 1, result.Output);
        Assert.Contains("overflow", result.Output);
        var index = Path.Combine(TestDir, "layouts", "index.json");
        var bytes = File.ReadAllBytes(index);
        Assert.Equal(2, RunCommand(args).ExitCode);
        Assert.Equal(bytes, File.ReadAllBytes(index));
    }

    [Fact]
    public void InstalledArtworkLibraryPreviewAndEditUseTheSameGuard()
    {
        var guide = JsonSerializer.Deserialize<JsonElement>(RunCommand("design", "guide", "project").Output);
        Assert.Contains("artwork.library", guide.GetProperty("instructions").GetString());
        const string file = "design.assets.json";
        const string key = "icons.mark";
        var path = Path.Combine(TestDir, file);
        var bytes = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAgAAAAICAYAAADED76LAAAAFklEQVR4nGP8z8DwnwEPYMInOXwUAAASWwIOH0pJXQAAAABJRU5ErkJggg==");
        File.WriteAllBytes(Path.Combine(TestDir, "new.png"), bytes);
        var input = JsonSerializer.Serialize(new
        {
            file = "new.png",
            sha256 = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)),
            width = 8,
            height = 8,
            provenance = "test"
        });
        var before = guide.GetProperty("library").GetRawText();
        File.WriteAllText(path, before);
        var rev = JsonSerializer.Deserialize<JsonElement>(RunCommand("design", "inspect", file).Output)
            .GetProperty("report").GetProperty("revision").GetString()!;
        string[] args = [file, "--target", key, "--themes", "night", "--expected", rev, "--input", input];
        var preview = RunCommand(["design", "preview", .. args]);
        Assert.True(preview.ExitCode == 0, preview.Output);
        Assert.NotEmpty(JsonSerializer.Deserialize<JsonElement>(preview.Output).GetProperty("thumbnail").GetBytesFromBase64());
        Assert.Equal(before, File.ReadAllText(path));
        Assert.Equal(0, RunCommand(["design", "edit", .. args]).ExitCode);
        var current = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(path)).GetProperty(key);
        Assert.Equal("mark.png", current.GetProperty("file").GetString());
        Assert.Equal("new.png", current.GetProperty("themes").GetProperty("night").GetProperty("file").GetString());
        Assert.Equal(2, RunCommand(["design", "edit", .. args]).ExitCode);
    }

    [Fact]
    public void InstalledFilmGuideSharesTitlesAndAssessesDecodedViews()
    {
        var guide = System.Text.Json.Nodes.JsonNode.Parse(RunCommand("design", "guide", "film").Output)!;
        var film = guide["film"]!;
        foreach (var (key, value) in guide["shared"]!.AsObject()) film[key] = value!.DeepClone();
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGPgZGBgAAAAKQAKuJp7QQAAAABJRU5ErkJggg==");
        var pin = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(png));
        var source = film.ToJsonString();
        foreach (var label in new[] { "title", "a", "b" })
        {
            File.WriteAllBytes(Path.Combine(TestDir, label + ".png"), png);
            source = source.Replace(label.ToUpperInvariant() + "_PIN", pin);
        }
        const string file = "guide.film.json";
        File.WriteAllText(Path.Combine(TestDir, file), source);
        var master = RunCommand("design", "film", file, "-o", "master", "--input", """{"mode":"frames","start":15,"count":1}""");
        Assert.True(master.ExitCode == 0, master.Output);
        var revision = JsonDocument.Parse(master.Output).RootElement.GetProperty("report").GetProperty("revision").GetString()!;
        var decoded = Directory.CreateDirectory(Path.Combine(TestDir, "decoded"));
        const string name = "frame-0015.png";
        File.Copy(Path.Combine(TestDir, "master", name), Path.Combine(decoded.FullName, name));
        var input = guide["assess"]!;
        input["start"] = 15;
        input["count"] = 1;
        input["view"] = guide["view"]!.DeepClone();
        input["view"]!["samples"] = new System.Text.Json.Nodes.JsonArray(15);
        var result = RunCommand("design", "film", file, "--previous", "master", "--expected", revision,
            "--input", input.ToJsonString(), "-o", "review");
        Assert.True(result.ExitCode == 0, result.Output);
        Assert.True(File.Exists(Path.Combine(TestDir, "review", "view.png")));
    }

    [Fact]
    public void FilmResourceLimitIsStructuredBeforePublication()
    {
        const string source = "check.film.json";
        File.WriteAllText(Path.Combine(TestDir, source), """
            {"version":1,"width":1920,"height":1081,"fps":30,"shots":[{"key":"Test","length":1,"frames":{}}],"moments":[0]}
            """);
        var result = RunCommand("design", "film", source, "-o", "movie");
        Assert.Equal(2, result.ExitCode);
        Assert.Contains("RESOURCE_LIMIT", result.Output);
        Assert.False(Directory.Exists(Path.Combine(TestDir, "movie")));
    }

    [Fact]
    public void DeliveryDriftAndLimitReturnSeparateDiagnosticsWithoutPublication()
    {
        const string recipe = """
            {"version":1,"inputs":{
              "a":{"file":"a.png","sha256":"c7512d308e042047f4be9c8660cd263194eae6d6663fb6938b71a5091b58167e"},
              "b":{"file":"b.png","sha256":"866bee3057ee5db1b5c615a3c2fecbbf578ce6ca2ab3ff220941b79a8d267401"}},
             "comparisons":{"ui.hover":{"reference":"a","actual":"b"}},
             "outputs":{"icon":{"layers":[{"input":"a"}],"widths":[32]}}}
            """;
        File.WriteAllBytes(Path.Combine(TestDir, "a.png"), Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGPgZGBgAAAAKQAKuJp7QQAAAABJRU5ErkJggg=="));
        File.WriteAllBytes(Path.Combine(TestDir, "b.png"), Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGPgYGBgAAAAJQAJdWWCkwAAAABJRU5ErkJggg=="));
        const string source = "check.delivery.json";
        File.WriteAllText(Path.Combine(TestDir, source), recipe);
        var drift = RunCommand("design", "export", source, "-o", "site");
        Assert.Equal(1, drift.ExitCode);
        Assert.Contains("changedPixels", drift.Output);
        Assert.Contains("ui.hover", drift.Output);
        Assert.False(Directory.Exists(Path.Combine(TestDir, "site")));
        File.WriteAllText(Path.Combine(TestDir, source), recipe.Replace("[32]", "[4096]"));
        var limit = RunCommand("design", "export", source, "-o", "site");
        Assert.Equal(2, limit.ExitCode);
        Assert.Contains("RESOURCE_LIMIT", limit.Output);
        Assert.False(Directory.Exists(Path.Combine(TestDir, "site")));
    }

    [Fact]
    public void InstalledDeliveryGuideExportsResponsiveFiles()
    {
        var bytes = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAIAAAABCAYAAAD0In+KAAAAEUlEQVR4nGP8z8Dwn4GBgQEADQUCAOAHawIAAAAASUVORK5CYII=");
        File.WriteAllBytes(Path.Combine(TestDir, "mark.png"), bytes);
        var topic = RunCommand("design", "guide", "delivery");
        var recipe = JsonSerializer.Deserialize<JsonElement>(topic.Output).GetProperty("recipe").GetRawText();
        File.WriteAllText(Path.Combine(TestDir, "site.delivery.json"),
            recipe.Replace("PIN", Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes))));
        var result = RunCommand("design", "export", "site.delivery.json", "-o", "site");
        Assert.True(result.ExitCode == 0, result.Output + result.Error);
        Assert.Contains("agd.raster-legibility.v1", result.Output);
        foreach (var file in new[] { "card-244.webp", "social-1200.jpeg", "icon-128.png", "index.json", "board.png", "index.html" })
            Assert.True(File.Exists(Path.Combine(TestDir, "site", file)));
    }

    [Fact]
    public void InstalledProjectGuideBuildsAcrossProcessesAndMeasuresRuntimeChanges()
    {
        JsonElement Run(params string[] args)
        {
            var result = RunCommand(["design", .. args]);
            Assert.True(result.ExitCode == 0, result.Output + result.Error);
            return JsonSerializer.Deserialize<JsonElement>(result.Output);
        }
        var guide = Run("guide", "project");
        const string file = "ui.project.json";
        foreach (var (key, name) in new[] { ("project", file), ("design", "shop.design.json"), ("system", "common.system.json"), ("theme", "night.theme.json") })
            File.WriteAllText(Path.Combine(TestDir, name), guide.GetProperty(key).GetRawText());
        Assert.Equal(4, Run("impact", file, "--target", "components.notice").GetProperty("report").GetProperty("total").GetInt32());
        var pin = Run("build", file, "-o", "first").GetProperty("report").GetProperty("revision").GetString()!;
        var warm = Run("build", file, "-o", "next", "--target", "controls.shop.idle", "--previous", "first", "--expected", pin);
        Assert.Equal(2, warm.GetProperty("report").GetProperty("counts").GetProperty("reused").GetInt32());
        var rules = Run("guide", "capture").GetProperty("input").GetRawText();
        const string actual = "next/controls.shop.idle.1x.png";
        Run("capture", actual, "--compare", "first/controls.shop.idle.1x.png", "--input", rules);
        var fail = RunCommand("design", "capture", actual, "--compare", "first/controls.shop.hover.1x.png", "--input", rules, "--preview");
        Assert.Equal(1, fail.ExitCode);
        Assert.NotEmpty(JsonSerializer.Deserialize<JsonElement>(fail.Output).GetProperty("thumbnail").GetBytesFromBase64());
        var damaged = Path.Combine(TestDir, "first", "controls.shop.hover.1x.png");
        File.WriteAllBytes(damaged, [1]);
        var diff = RunCommand("design", "diff", file, "--previous", "first", "--expected", pin);
        Assert.Equal(1, diff.ExitCode);
        Assert.Equal(1, JsonSerializer.Deserialize<JsonElement>(diff.Output).GetProperty("report").GetProperty("counts").GetProperty("damaged").GetInt32());
        Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(damaged));
        var theme = System.Text.Json.Nodes.JsonNode.Parse(guide.GetProperty("theme").GetRawText())!;
        theme["roles"]!["card.hover"]!["background"] = "ink.muted";
        File.WriteAllText(Path.Combine(TestDir, "night.theme.json"), theme.ToJsonString());
        var counts = Run("build", file, "-o", "changed", "--previous", "first", "--expected", pin)
            .GetProperty("report").GetProperty("counts");
        Assert.Equal(2, counts.GetProperty("changed").GetInt32());
        Assert.Equal(2, counts.GetProperty("reused").GetInt32());
    }

    [Fact]
    public void InstalledWebGuideComparesRgbAndRgba()
    {
        var guide = RunCommand("design", "guide", "web");
        Assert.Equal(0, guide.ExitCode);
        var command = JsonSerializer.Deserialize<JsonElement>(guide.Output).GetProperty("cli").GetString()!;
        File.WriteAllBytes(Path.Combine(TestDir, "actual.png"), Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAIAAAABCAIAAAB7QOjdAAAAD0lEQVR4nGP8z8DAwMAAAAYIAQHLR3Z1AAAAAElFTkSuQmCC"));
        File.WriteAllBytes(Path.Combine(TestDir, "approved.png"), Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAIAAAABCAYAAAD0In+KAAAAEUlEQVR4nGP8z8Dwn4GBgQEADQUCAOAHawIAAAAASUVORK5CYII="));
        var result = RunCommand(command.Split(' ')[1..]);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("pass", JsonSerializer.Deserialize<JsonElement>(result.Output).GetProperty("report").GetProperty("verdict").GetString());
    }

    [Fact]
    public void FreshProcessesDiscoverEditReopenAndExport()
    {
        JsonElement Design(params string[] args)
        {
            var result = RunCommand(["design", .. args]);
            Assert.True(result.ExitCode == 0, result.Output + result.Error);
            return JsonSerializer.Deserialize<JsonElement>(result.Output);
        }
        const string file = "shop.design.json";
        const string target = "shop.rescue.title";
        var guide = Design("guide");
        Design("create", file, "--input", guide.GetProperty("example").GetRawText());
        var prior = Design("inspect", file, "--target", target).GetProperty("report");
        var revision = prior.GetProperty("revision").GetString()!;
        const string edits = """[{"target":"shop.rescue.title","set":{"text":"Save"}}]""";
        var changed = Design("edit", file, "--expected", revision, "--edits", edits, "--preview");
        Assert.NotEmpty(changed.GetProperty("thumbnail").GetBytesFromBase64());
        var after = Design("inspect", file, "--target", target).GetProperty("report");
        Assert.Equal("Save", after.GetProperty("map")[0].GetProperty("value").GetString());
        Assert.Equal(changed.GetProperty("report").GetProperty("nativeSha256").GetString(), after.GetProperty("nativeSha256").GetString());
        Assert.NotEqual(0, RunCommand("design", "edit", file, "--expected", revision, "--edits", edits).ExitCode);
        Design("export", file, "-o", "snapshot.agd.json");
        Assert.True(File.Exists(Path.Combine(TestDir, "snapshot.agd.json")));
        var missing = RunCommand("design", "inspect", "absent.design.json");
        Assert.NotEqual(0, missing.ExitCode);
        Assert.DoesNotContain(TestDir, missing.Output + missing.Error);
        Assert.Contains("FILE_NOT_FOUND", missing.Output);
    }
}
