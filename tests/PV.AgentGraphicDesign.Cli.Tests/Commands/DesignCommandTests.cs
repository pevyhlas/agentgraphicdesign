using System.Text.Json;
using Xunit;

namespace PV.AgentGraphicDesign.Cli.Tests.Commands;

public sealed class DesignCommandTests : CommandTestBase
{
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
