using System.Text.Json;
using Xunit;

namespace PV.AgentGraphicDesign.Cli.Tests.Commands;

/// <summary>
/// CLI plumbing for `agd contact-sheet`: it composes several documents into one
/// PNG file and fails cleanly when an input is missing.
/// </summary>
public class ContactSheetCommandTests : CommandTestBase
{
    private static readonly byte[] PngMagic = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    [Fact]
    public void ContactSheet_TwoDocuments_WritesPng()
    {
        CreateTestDocument("a", 100, 100);
        CreateTestDocument("b", 100, 100);
        var outPath = Path.Combine(TestDir, "sheet.png");

        var (exitCode, output, stderr) = RunCommand(
            "contact-sheet", "a.agd.json", "b.agd.json", "-o", "sheet.png", "--cell", "64");

        Assert.True(exitCode == 0, $"exit {exitCode}: {stderr}\n{output}");
        Assert.True(File.Exists(outPath));
        var bytes = File.ReadAllBytes(outPath);
        Assert.True(bytes.Length > PngMagic.Length);
        Assert.Equal(PngMagic, bytes.Take(PngMagic.Length));
    }

    [Fact]
    public void ContactSheet_MissingInput_ReturnsError()
    {
        CreateTestDocument("a", 100, 100);

        var (exitCode, _, _) = RunCommand(
            "contact-sheet", "a.agd.json", "missing.agd.json", "-o", "sheet.png");

        Assert.NotEqual(0, exitCode);
    }

    [Fact]
    public void ContactSheet_StoreFreeOrderedCaptionsAndNoPartialOutput()
    {
        var input = CreateTestDocument("mark", 100, 30);
        var source = Directory.CreateDirectory(Path.Combine(TestDir, "source")).FullName;
        const string name = "mark#file.png";
        var path = Path.Combine(source, name);
        File.Copy(input, path);
        var bytes = File.ReadAllBytes(path);
        var output = Path.Combine(TestDir, "sheet.png");
        var (exit, json, error) = RunCommandIn(source, "contact-sheet", name, name, "--sizes", "64,16",
            "--backgrounds", "rgb(0,0,0),checker", "--zoom", "3", "--labels", "--label", "A", "--label", "B",
            "--no-system-fonts", "-o", output, "-f", "json");
        Assert.True(exit == 0, $"{json}\n{error}");
        using var report = JsonDocument.Parse(json);
        var data = report.RootElement.GetProperty("data");
        Assert.Equal(JsonValueKind.Null, data.GetProperty("path").ValueKind);
        Assert.Equal("B", data.GetProperty("refs")[1].GetProperty("label").GetString());
        Assert.Equal("#000000", data.GetProperty("conditions")[0].GetProperty("background").GetString());
        Assert.Equal(64, data.GetProperty("cells")[0].GetProperty("renderWidth").GetInt32());
        Assert.Equal(19, data.GetProperty("cells")[0].GetProperty("renderHeight").GetInt32());
        var prior = File.ReadAllBytes(output);
        void Reject(int expected, string code, params string[] args)
        {
            var result = RunCommandIn(source, ["contact-sheet", .. args]);
            Assert.Equal(expected, result.ExitCode);
            Assert.Equal(code, JsonElement.Parse(result.Output).GetProperty("error").GetProperty("code").GetString());
            Assert.Equal(prior, File.ReadAllBytes(output));
            Assert.Equal(bytes, File.ReadAllBytes(path));
            Assert.Equal(path, Assert.Single(Directory.EnumerateFileSystemEntries(source)));
        }
        Reject(4, "INVALID_ARGUMENTS", name, "-o", name, "-f", "json");
        Reject(4, "INVALID_ARGUMENTS", name, name, "--label", "one", "-o", output, "-f", "json");
        Reject(4, "INVALID_ARGUMENTS", name, "--condition", "{\"size\":16,\"size\":18}", "-o", output, "-f", "json");
        Reject(4, "INVALID_ARGUMENTS", name, "--transpose", "-o", output, "-f", "json");
        Reject(1, "RESOURCE_LIMIT", "missing", "--sizes", string.Join(',', Enumerable.Range(1, 32)),
            "--backgrounds", "null,checker", "-o", output, "-f", "json");
    }
}
