using System.Security.Cryptography;
using System.Text.Json;
using PV.AgentGraphicDesign.Core.Documents.Nodes;
using PV.AgentGraphicDesign.Core.Rendering;
using PV.AgentGraphicDesign.Core.Serialization;
using Xunit;

namespace PV.AgentGraphicDesign.Core.Tests.Rendering;

// Run in a fresh measured process per scenario (scripts/legibility-evidence.sh).
internal static class LegibilityEvidence
{
    internal static async Task<int> Run(string scenario)
    {
        var root = Directory.CreateTempSubdirectory("agd-analysis-trial-").FullName;
        try { await Measure(root, scenario); }
        finally { Directory.Delete(root, true); }
        return 0;
    }

    private static async Task Measure(string root, string scenario)
    {
        var doc = new DocumentEngine().CreateDocument("control", 1024, 1024);
        var input = Path.Combine(root, "scene");
        var request = new LegibilityRequest([8], ["#ffffff", "#000000", "#123456", "#abcdef"],
            ReferenceSize: 1024, MinContrast: 1, SafeZone: true, StrictFonts: true);
        int draws, loads = 0, decodes = 0;
        long text = 0, outputPixels = 0;
        var refuse = false;
        Guid? crop = null;
        const int words = 1907;
        switch (scenario)
        {
            case "pixels":
            case "regions":
                var exact = scenario == "pixels";
                var count = exact ? 7 : 33;
                for (var i = 0; i < count; i++)
                    doc.Root.Children.Add(new RectangleNode
                    {
                        Width = 24,
                        Height = 1024,
                        Transform = new() { X = i * 30 },
                        Order = $"a0{i:D2}1"
                    });
                request = request with
                {
                    Sizes = exact ? [1024, 1023, 1022, 1021, 1020, 989, 957, 940] : Enumerable.Repeat(485, 8).ToArray(),
                    Regions = exact ? null : doc.Root.Children.Take(32).Select(n => n.Id).ToArray()
                };
                draws = 8 * (count + 1);
                outputPixels = (count + 1) * request.Sizes.Sum(s => (long)s * s);
                Assert.Equal(exact ? 64_000_000 : 63_981_200, outputPixels);
                break;
            case "fonts":
            case "bytes":
            case "combined":
                var combined = scenario == "combined";
                var many = scenario != "bytes";
                if (combined)
                {
                    // Mix the limits: repeated shaping and decoding, all regions, all sizes,
                    // four grounds, 4096 loaded faces and exactly 64 MiB of inputs.
                    doc.Root.Children.Add(new TextNode
                    {
                        Text = string.Join(' ', Enumerable.Repeat("A", words)),
                        MaxWidth = 100000,
                        FontSize = 16,
                        FontWeight = 400,
                        FontFamily = "Inter"
                    });
                    doc.Root.Children.Add(new ImageNode
                    {
                        Src = AnalysisObserver.Png(2000),
                        Width = 36,
                        Height = 36,
                        Order = "a1"
                    });
                    for (var i = 0; i < 31; i++)
                        doc.Root.Children.Add(new RectangleNode
                        {
                            Width = 24,
                            Height = 1024,
                            Transform = new() { X = 40 + i * 30 },
                            Order = $"a2{i:D2}1"
                        });
                }
                else
                    doc.Root.Children.Add(new TextNode { Text = "A", FontFamily = SessionTestFont.Family, FontWeight = 400, FontSize = 400 });
                var directories = Enumerable.Range(0, many ? 16 : 1).Select(i => $"faces{i}").ToArray();
                var font = SessionTestFont.Create();
                var remaining = 64L * 1024 * 1024 - System.Text.Encoding.UTF8.GetByteCount(DocumentSerializer.Serialize(doc));
                var filesLeft = many ? 4096 : 8;
                foreach (var directory in directories)
                {
                    var folder = Directory.CreateDirectory(Path.Combine(root, directory));
                    for (var i = 0; i < (many ? 256 : 8); i++)
                    {
                        using var file = File.Create(Path.Combine(folder.FullName, $"face{i}.ttf"));
                        file.Write(font);
                        if (combined) file.SetLength(remaining / filesLeft);
                        else if (!many) file.SetLength(Math.Min(remaining, 8L * 1024 * 1024));
                        remaining -= file.Length;
                        filesLeft--;
                    }
                }
                if (combined || !many) Assert.Equal(0, remaining);
                request = request with
                {
                    Sizes = Enumerable.Repeat(combined ? 485 : 1024, 8).ToArray(),
                    FontDirectories = directories,
                    Regions = combined ? doc.Root.Children.Take(32).Select(n => n.Id).ToArray() : null
                };
                loads = many ? 4096 : 8;
                draws = combined ? 272 : 16;
                text = combined ? 63_962_653 : 17 * 65; // The diagnostic walk also measures the line.
                decodes = combined ? 16 : 0;
                outputPixels = combined ? 63_981_200 : 16_777_216;
                break;
            case "wrap":
            case "wrap-over":
                refuse = scenario == "wrap-over";
                var wrapped = new TextNode
                {
                    Text = string.Join(' ', Enumerable.Repeat("A", words)),
                    MaxWidth = 100000,
                    FontSize = 16,
                    FontWeight = 400,
                    FontFamily = "Inter",
                    Transform = new() { ScaleX = 0.01 }
                };
                // D-10 includes hidden geometry in the group crop, but never draws it.
                // This line adds 37,347 (or 37,348) units once, outside the repeated shapes.
                var hidden = new TextNode
                {
                    Text = new string('A', refuse ? 37284 : 37283),
                    FontSize = 1,
                    Transform = new() { ScaleX = 0.01 },
                    Visible = false,
                    Order = "a1"
                };
                var group = new GroupNode
                {
                    Children = [wrapped, hidden, new RectangleNode { Width = 1024, Height = 1024, Order = "a2" }]
                };
                doc.Root.Children.Add(group);
                crop = group.Id;
                request = request with { Sizes = Enumerable.Repeat(1024, 8).ToArray(), Regions = [group.Id], SafeZone = false };
                draws = 16;
                text = (1 + draws) * (Enumerable.Range(2, words - 1).Sum(k => 2 * k - 1 + 64) + 2 * words - 1 + 64);
                text += hidden.Text.Length + 64;
                Assert.Equal(refuse ? 64_000_001 : 64_000_000, text);
                break;
            case "images":
            case "image-over":
                refuse = scenario == "image-over";
                doc.Root.Children.Add(new ImageNode
                {
                    Src = AnalysisObserver.Png(refuse ? 8000 : 2000),
                    Width = 1024,
                    Height = 1024
                });
                if (refuse)
                    doc.Root.Children.Add(new ImageNode { Src = AnalysisObserver.Png(1), Width = 1, Height = 1, Order = "a1" });
                request = request with { Sizes = Enumerable.Repeat(8, 8).ToArray() };
                draws = decodes = refuse ? 1 : 16;
                break;
            default:
                throw new ArgumentException("Unknown evidence case", nameof(scenario));
        }

        File.WriteAllText(input, DocumentSerializer.Serialize(doc));
        if (scenario is "combined" or "bytes")
            Assert.Equal(64L * 1024 * 1024, Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Sum(p => new FileInfo(p).Length));
        string[] Inventory() => Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal).Select(p => p + (File.Exists(p) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))) : "/")).ToArray();
        var before = Inventory();
        var observer = new AnalysisObserver();
        var copies = 0;
        var service = new VectorLegibility(observer, onCopy: () => copies++);
        var call = service.AnalyzeAsync(new("scene", crop), request, root);
        if (refuse)
        {
            var error = await Assert.ThrowsAsync<DocumentEngineException>(() => call);
            Assert.Equal(EngineErrors.ResourceLimit, error.Code);
        }
        else
        {
            var report = await call;
            Assert.Equal(8, report.Steps.Length);
            Assert.All(report.Steps, step =>
            {
                Assert.NotNull(step.Measurements);
                Assert.Equal((step.Size, step.Size), (step.Width, step.Height));
            });
        }
        Assert.Equal(before, Inventory());
        Assert.Equal((1, 1, draws, loads), (copies, observer.Sessions, observer.Draws, observer.Loads));
        Assert.Equal(decodes, observer.Decodes.Count);
        Assert.All(observer.Decodes, image => Assert.Equal(IntPtr.Zero, image.Handle));
        var work = observer.Work!;
        Assert.Equal(decodes == 0 ? 0 : 64_000_000, work.SourcePixels);
        if (!refuse) Assert.Equal(text, work.TextUnits);
        if (scenario == "wrap-over") Assert.Equal(text - (2 * words - 1 + 64), work.TextUnits);
        if (outputPixels == 0 && !refuse) outputPixels = request.Sizes.Sum(s => 2L * s * s);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            scenario,
            refuse,
            copies,
            observer.Draws,
            observer.Loads,
            outputPixels,
            decodes,
            work.SourcePixels,
            work.TextUnits
        }));
    }
}
