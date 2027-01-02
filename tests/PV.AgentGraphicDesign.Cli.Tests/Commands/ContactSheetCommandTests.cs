using System.Text;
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
    public void ContactSheet_MalformedParentGradientPreservesOutput()
    {
        const string node = "33333333-3333-3333-3333-333333333333";
        const string raw = """
            {"version":1,"id":"11111111-1111-1111-1111-111111111111","name":"mark","revn":1,
             "canvas":{"width":64,"height":64},"root":{"type":"frame","id":"22222222-2222-2222-2222-222222222222",
             "width":64,"height":64,"style":{"fill":{"gradient":{"type":"linear","stops":[null]}}},
             "children":[{"type":"rectangle","id":"33333333-3333-3333-3333-333333333333","width":16,"height":8}]}}
            """;
        var input = Path.Combine(TestDir, "mark.json");
        var output = Path.Combine(TestDir, "sheet.png");
        File.WriteAllText(input, raw);
        File.WriteAllBytes(output, PngMagic);
        var result = RunCommand("contact-sheet", $"mark.json#{node}", "-o", "sheet.png", "-f", "json");
        Assert.Equal(1, result.ExitCode);
        var envelope = JsonElement.Parse(result.Output);
        Assert.False(envelope.GetProperty("ok").GetBoolean());
        Assert.Equal("PARSE_ERROR", envelope.GetProperty("error").GetProperty("code").GetString());
        Assert.DoesNotContain(TestDir, result.Output);
        Assert.Equal(raw, File.ReadAllText(input));
        Assert.Equal(PngMagic, File.ReadAllBytes(output));
        Assert.Equal(2, Directory.GetFileSystemEntries(TestDir).Length);
    }

    [Fact]
    public void ContactSheet_RefusesOutputUnderInputFontDirectoryBeforeChangingIt()
    {
        var input = CreateTestDocument("mark", 64, 64);
        var fonts = Directory.CreateDirectory(Path.Combine(TestDir, "fonts")).FullName;
        var files = Enumerable.Range(0, 255).Select(i => Path.Combine(fonts, $"{i:D3}.txt")).ToArray();
        foreach (var file in files)
            File.WriteAllText(file, "prior");
        var existing = Path.Combine(fonts, "existing.png");
        Assert.Equal(0, RunCommand("contact-sheet", input, "--cell", "16", "-o", existing).ExitCode);
        var prior = File.ReadAllBytes(existing);
        Assert.Equal(PngMagic, prior.Take(PngMagic.Length));
        foreach (var output in new[] { "fonts/sheet.png", "fonts/sub/sheet.png", "fonts/existing.png" })
        {
            var result = RunCommand("contact-sheet", input, "--font-dir", "./fonts", "-o", output, "-f", "json");
            Assert.Equal(4, result.ExitCode);
            Assert.Equal("INVALID_ARGUMENTS", JsonElement.Parse(result.Output).GetProperty("error").GetProperty("code").GetString());
            Assert.Equal(files.Append(existing), Directory.GetFileSystemEntries(fonts).Order(StringComparer.Ordinal));
            Assert.Equal(prior, File.ReadAllBytes(existing));
            Assert.All(files, f => Assert.Equal("prior", File.ReadAllText(f)));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ContactSheet_DefaultTextShowsBoundsThenFontNotes(bool matrix)
    {
        var id = WriteTextFixture(1);
        string[] options = matrix ? ["--sizes", "native"] : [];
        var result = RunCommand(["contact-sheet", $"text.json#{id}", "--no-system-fonts", .. options, "-o", "sheet.png"]);
        Assert.Equal(0, result.ExitCode);
        var bounds = result.Output.IndexOf("BOUNDS_DIAGNOSTIC", StringComparison.Ordinal);
        Assert.True(bounds >= 0 && result.Output.IndexOf("FONT_SUBSTITUTED", StringComparison.Ordinal) > bounds, result.Output);
    }

    [Fact]
    public void ContactSheet_IndentationCountsBeforeReplacingPng()
    {
        WriteTextFixture(64);
        string[] Args(int sizes) => ["contact-sheet", .. Enumerable.Repeat("text.json", 8),
            "--no-system-fonts", "--sizes", string.Join(',', Enumerable.Repeat("8", sizes)), "-o", "sheet.png"];
        var small = RunCommand([.. Args(27), "-f", "json"]);
        Assert.Equal(0, small.ExitCode);
        var data = JsonElement.Parse(small.Output).GetProperty("data");
        Assert.Equal(64, data.GetProperty("cells")[0].GetProperty("diagnostics").GetArrayLength());
        Assert.InRange(Encoding.UTF8.GetByteCount(data.GetRawText()), 3_500_000, 4 * 1024 * 1024);
        var prior = File.ReadAllBytes(Path.Combine(TestDir, "sheet.png"));
        var large = RunCommand([.. Args(32), "-f", "json"]);
        Assert.Equal(1, large.ExitCode);
        Assert.Equal("OUTPUT_TOO_LARGE", JsonElement.Parse(large.Output).GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(prior, File.ReadAllBytes(Path.Combine(TestDir, "sheet.png")));
        // The same compact map fits; text mode prints a bounded summary.
        var text = RunCommand(Args(32));
        Assert.Equal(0, text.ExitCode);
        Assert.Equal(64, text.Output.Split("FONT_SUBSTITUTED").Length - 1);
        Assert.Contains("DIAGNOSTICS_TRUNCATED", text.Output);
        Assert.Contains("Split", text.Output);
    }

    private Guid WriteTextFixture(int count)
    {
        var children = Enumerable.Range(0, count).Select(i => new
        {
            type = "text",
            id = Guid.NewGuid(),
            order = $"a{i:D2}1",
            text = "A",
            fontSize = 24,
            fontFamily = new string('M', 110) + $"{i:D2}",
            typographyTokenRef = count == 1 ? "{absent}" : null
        }).ToArray();
        File.WriteAllBytes(Path.Combine(TestDir, "text.json"), JsonSerializer.SerializeToUtf8Bytes(new
        {
            version = 1,
            id = Guid.NewGuid(),
            name = "mark",
            revn = 1,
            canvas = new { width = 64, height = 64 },
            root = new { type = "frame", id = Guid.NewGuid(), width = 64, height = 64, children }
        }));
        return children[0].id;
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
