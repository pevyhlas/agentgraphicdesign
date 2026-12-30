using System.Text.Json;
using Xunit;

namespace PV.AgentGraphicDesign.Cli.Tests.Commands;

public sealed class DesignCommandTests : CommandTestBase
{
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
