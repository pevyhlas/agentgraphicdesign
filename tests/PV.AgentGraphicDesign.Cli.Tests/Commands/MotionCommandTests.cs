using System.Text.Json;
using Xunit;

namespace PV.AgentGraphicDesign.Cli.Tests.Commands;

public sealed class MotionCommandTests : CommandTestBase
{
    [Fact]
    public void MotionGuideReviewsAndSavesOneRegionalChangeAndOneRetime()
    {
        var guide = JsonSerializer.Deserialize<JsonElement>(RunCommand("design", "guide", "motion").Output);
        Assert.Contains("motion.illustrations", guide.GetProperty("instructions").GetString());
        const string file = "signal.sprite.json";
        var path = Path.Combine(TestDir, file);
        var source = guide.GetProperty("sprite").GetRawText();
        File.WriteAllText(path, source);
        var inspect = RunCommand("design", "inspect", file);
        if (OperatingSystem.IsLinux() && System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.X64)
        {
            var revision = JsonSerializer.Deserialize<JsonElement>(inspect.Output).GetProperty("report").GetProperty("revision").GetString()!;
            string[] args = [file, "--expected", revision, "--input", guide.GetProperty("input").GetRawText()];
            var preview = RunCommand(["design", "preview", .. args]);
            Assert.Equal(0, preview.ExitCode);
            Assert.Equal(source, File.ReadAllText(path));
            var timeline = JsonSerializer.Deserialize<JsonElement>(preview.Output)
                .GetProperty("report").GetProperty("cases")[0].GetProperty("timeline");
            Assert.Equal(0, timeline[0].GetProperty("pixelsChanged").GetInt32());
            Assert.True(timeline[1].GetProperty("pixelsChanged").GetInt32() > 0);
            Assert.Equal(0, timeline[2].GetProperty("pixelsChanged").GetInt32());
            Assert.Equal(21, timeline[2].GetProperty("previousTick").GetInt32());
            Assert.Equal(26, timeline[2].GetProperty("tick").GetInt32());
            Assert.Equal(0, RunCommand(["design", "edit", .. args]).ExitCode);
            Assert.Equal(2, RunCommand(["design", "edit", .. args]).ExitCode);
            Assert.Equal(0, RunCommand("design", "export", file, "-o", "signal").ExitCode);
            var map = File.ReadAllText(Path.Combine(TestDir, "signal", "map.json"));
            Assert.DoesNotContain("adjustments", map);
            Assert.DoesNotContain("previousTick", map);
            Assert.Equal(26, JsonSerializer.Deserialize<JsonElement>(map).GetProperty("timeline")[2].GetProperty("tick").GetInt32());
        }
        else
        {
            Assert.Equal(2, inspect.ExitCode);
            Assert.Equal(source, File.ReadAllText(path));
        }
    }
}
