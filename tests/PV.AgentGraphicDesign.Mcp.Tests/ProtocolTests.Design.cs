using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PV.AgentGraphicDesign.Core;
using PV.AgentGraphicDesign.Core.Compiler;
using Xunit;

namespace PV.AgentGraphicDesign.Mcp.Tests;

public partial class ProtocolTests
{
    [Fact]
    public async Task MotionGuideExposesRegionalEditsAndRestingExposureShift()
    {
        await StartServerAsync();
        await InitializeAsync();
        var enabled = OperatingSystem.IsLinux() &&
            System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.X64;
        var capabilities = ParseToolResult(await CallToolAsync("get_capabilities", new { }));
        Assert.Equal(enabled, capabilities.GetProperty("domains").GetProperty("sharedIllustrations").GetBoolean());
        Task<JsonElement> Run(object request) => CallToolAsync("design", new { request });
        var guide = ParseToolResult(await Run(new { action = "guide", target = "motion" }));
        const string source = "signal.sprite.json";
        var created = await Run(new { action = "create", source, input = guide.GetProperty("sprite") });
        var file = Path.Combine(_testDir, source);
        if (enabled)
        {
            var expected = ParseToolResult(created).GetProperty("revision").GetString();
            var input = guide.GetProperty("input");
            var bytes = File.ReadAllBytes(file);
            var preview = await Run(new { action = "preview", source, expected, input });
            Assert.Equal("image", preview.GetProperty("content")[1].GetProperty("type").GetString());
            Assert.Equal(bytes, File.ReadAllBytes(file));
            var rows = ParseToolResult(preview).GetProperty("cases")[0].GetProperty("timeline");
            Assert.True(rows[1].GetProperty("pixelsChanged").GetInt32() > 0);
            Assert.Equal(6, rows[1].GetProperty("previousTicks").GetInt32());
            Assert.Equal(11, rows[1].GetProperty("ticks").GetInt32());
            var edit = new { action = "edit", source, expected, input, target = "idle.c" };
            var row = ParseToolResult(await Run(edit)).GetProperty("cases")[0].GetProperty("timeline")[0];
            Assert.True(JsonElement.DeepEquals(rows[2].GetProperty("previousTick"), row.GetProperty("previousTick")));
            Assert.Equal(26, row.GetProperty("tick").GetInt32());
            Assert.Equal(0, row.GetProperty("pixelsChanged").GetInt32());
            AssertWireError(await Run(edit), "STALE_DESIGN");
        }
        else
        {
            Assert.True(created.GetProperty("isError").GetBoolean());
            Assert.False(File.Exists(file));
        }
    }

    [Fact]
    public async Task MotionReportOverflowRefusesBeforeSaveAndFrameFocusRetainsTheBatch()
    {
        await StartServerAsync();
        await InitializeAsync();
        const string source = "large.sprite.json";
        static string Key(char c, int i) => new string(c, 62) + $"{i:D2}";
        var layers = Enumerable.Range(0, 16).Select(i => new
        {
            key = Key('l', i),
            shape = "rect",
            rect = new[] { 0, 0, 1, 1 },
            color = "#112233FF"
        }).ToArray();
        var cels = Enumerable.Range(0, 64).Select(i => new { version = 1, key = Key('c', i), width = 1, height = 1, layers });
        var sockets = Enumerable.Range(0, 16).ToDictionary(i => Key('s', i), _ => new[] { -8192, -8192 });
        var frames = Enumerable.Range(0, 64).Select(i => new
        {
            key = Key('f', i),
            cel = Key('c', i),
            pivot = new[] { -8192, -8192 },
            ticks = 1,
            sockets
        }).ToArray();
        var clips = new[] { new { key = "idle", direction = "front", variant = "normal", loop = true, frames } };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new { version = 1, key = "test", ticksPerSecond = 1, cels, clips });
        Assert.InRange(bytes.Length, 200000, 262144);
        var path = Path.Combine(_testDir, source);
        File.WriteAllBytes(path, bytes);
        var expected = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var input = new[] { new { target = "idle." + frames[0].key, frame = frames[0] with { ticks = 9 } } };
        Task<JsonElement> Edit(string? target) => CallToolAsync("design", new { request = new { action = "edit", source, expected, input, target } });
        var refused = await Edit(null);
        Assert.Equal(bytes, File.ReadAllBytes(path));
        if (OperatingSystem.IsLinux() && System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.X64)
        {
            AssertWireError(refused, EngineErrors.ResourceLimit);
            Assert.Contains("clip.frame", refused.GetRawText());
            var retry = await Edit("idle." + frames[63].key);
            Assert.InRange(Encoding.UTF8.GetByteCount(retry.GetRawText()), 100000, 524288);
            var result = ParseToolResult(retry);
            Assert.True(result.GetProperty("saved").GetBoolean());
            var last = result.GetProperty("cases")[0].GetProperty("timeline")[0];
            Assert.Equal(63, last.GetProperty("previousTick").GetInt32());
            Assert.Equal(71, last.GetProperty("tick").GetInt32());
            Assert.Equal(9, JsonSerializer.Deserialize<JsonElement>(File.ReadAllBytes(path))
                .GetProperty("clips")[0].GetProperty("frames")[0].GetProperty("ticks").GetInt32());
        }
        else Assert.True(refused.GetProperty("isError").GetBoolean());
    }

    [Fact]
    public async Task GalleryMeasuresTheWholeToolResultBeforePublishing()
    {
        await StartServerAsync();
        await InitializeAsync();
        const string source = "large.design.json";
        Task<JsonElement> Run(string output) => CallToolAsync("design", new
        {
            request = new { action = "gallery", source, compare = new[] { source }, widths = Enumerable.Range(240, 8), output }
        });
        void WriteColumn(int count)
        {
            var design = new
            {
                version = 1,
                theme = "night",
                canvas = new[] { 240, 4096 },
                column = new string('a', 64),
                children = Enumerable.Range(0, count).Select(i => new { text = new string('b', 62) + $"{i:D2}", value = "i" })
            };
            File.WriteAllText(Path.Combine(_testDir, source), JsonSerializer.Serialize(design));
        }
        WriteColumn(36);
        var allowed = await Run("small");
        AssertWireError(allowed, "DESIGN_INCOMPLETE");
        Assert.InRange(Encoding.UTF8.GetByteCount(allowed.GetRawText()), 262144, 524288);
        Assert.True(File.Exists(Path.Combine(_testDir, "small", "index.json")));
        WriteColumn(72);
        var refused = await Run("oversize");
        AssertWireError(refused, EngineErrors.ResourceLimit);
        Assert.Contains("gallery result bytes", refused.GetRawText());
        Assert.False(Directory.Exists(Path.Combine(_testDir, "oversize")));
    }

    [Fact]
    public async Task GalleryConfinesBothTreesAndReturnsNegativeEvidence()
    {
        await StartServerAsync();
        await InitializeAsync();
        var capabilities = ParseToolResult(await CallToolAsync("get_capabilities", new { }));
        Assert.Equal(1, capabilities.GetProperty("formats").GetProperty("layoutGallery").GetInt32());
        Assert.True(capabilities.GetProperty("domains").GetProperty("layoutGallery").GetBoolean());
        Task<JsonElement> Run(object request) => CallToolAsync("design", new { request });
        var guide = ParseToolResult(await Run(new { action = "guide", target = "gallery" }));
        const string action = "gallery", source = "shop.design.json", output = "layouts";
        var design = guide.GetProperty("design").GetRawText();
        File.WriteAllText(Path.Combine(_testDir, source), design.Replace("Recruit", "Recruitment"));
        File.WriteAllText(Path.Combine(_testDir, "before.design.json"), design);
        AssertWireError(await Run(new { action, source, output, compare = new[] { "../before.design.json" } }), "PATH_ESCAPE");
        AssertWireError(await Run(new { action, source, output = "../out", compare = new[] { "before.design.json" } }), "PATH_ESCAPE");
        var result = await Run(guide.GetProperty("request"));
        AssertWireError(result, "DESIGN_FAIL");
        Assert.Contains("shop.recruit.title", result.GetRawText());
        Assert.True(File.Exists(Path.Combine(_testDir, output, "index.html")));
        var missing = await Run(new { action, source, output = "gap", compare = new[] { "missing.design.json" } });
        AssertWireError(missing, "DESIGN_INCOMPLETE");
        Assert.True(File.Exists(Path.Combine(_testDir, "gap", "index.json")));
    }

    [Fact]
    public async Task DesignArtworkLibraryVerifiesReplacementInsideRootAndRejectsStaleWrite()
    {
        await StartServerAsync();
        await InitializeAsync();
        Task<JsonElement> Run(object request) => CallToolAsync("design", new { request });
        var guide = ParseToolResult(await Run(new { action = "guide", target = "project" }));
        const string source = "design.assets.json";
        const string target = "icons.mark";
        var path = Path.Combine(_testDir, source);
        var before = guide.GetProperty("library").GetRawText();
        File.WriteAllText(path, before);
        var bytes = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAgAAAAICAYAAADED76LAAAAFklEQVR4nGP8z8DwnwEPYMInOXwUAAASWwIOH0pJXQAAAABJRU5ErkJggg==");
        File.WriteAllBytes(Path.Combine(_testDir, "new.png"), bytes);
        var sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var expected = ParseToolResult(await Run(new { action = "inspect", source, target })).GetProperty("revision").GetString();
        object Request(string action, string file) => new
        {
            action,
            source,
            target,
            expected,
            themes = new[] { "night" },
            input = new { file, width = 8, height = 8, sha256, provenance = "test" }
        };
        Assert.True((await Run(Request("edit", "../new.png"))).GetProperty("isError").GetBoolean());
        var preview = await Run(Request("preview", "new.png"));
        Assert.Equal("image", preview.GetProperty("content")[1].GetProperty("type").GetString());
        Assert.Equal(before, File.ReadAllText(path));
        var edit = Request("edit", "new.png");
        var result = ParseToolResult(await Run(edit));
        Assert.Equal(ParseToolResult(preview).GetProperty("cases")[0].GetProperty("proposedRevision").GetString(),
            result.GetProperty("revision").GetString());
        Assert.True(result.GetProperty("saved").GetBoolean());
        Assert.True((await Run(edit)).GetProperty("isError").GetBoolean());
    }

    [Fact]
    public async Task FilmRefusesMissingProductionAndConfinesOutputs()
    {
        await StartServerAsync();
        await InitializeAsync();
        Task<JsonElement> Run(object request) => CallToolAsync("design", new { request });
        var guide = ParseToolResult(await Run(new { action = "guide", target = "film" }));
        Assert.Equal("heading", guide.GetProperty("shared").GetProperty("overlays")[0].GetProperty("use").GetString());
        Assert.Equal(360, guide.GetProperty("view").GetProperty("width").GetInt32());
        const string source = "kit.film.json";
        const string action = "film";
        var manifest = guide.GetProperty("film").GetRawText();
        foreach (var key in new[] { "TITLE_PIN", "A_PIN", "B_PIN" }) manifest = manifest.Replace(key, new string('a', 64));
        File.WriteAllText(Path.Combine(_testDir, source), manifest);
        AssertWireError(await Run(new { action, source, output = "../movie" }), "PATH_ESCAPE");
        AssertWireError(await Run(new
        {
            action,
            source,
            output = "next",
            previous = "../outside",
            expected = new string('a', 64),
            input = new { mode = "frames" }
        }), "PATH_ESCAPE");
        Assert.False(Directory.Exists(Path.Combine(_testDir, "next")));
        AssertWireError(await Run(new { action, source, output = "review" }), "DESIGN_INCOMPLETE");
        Assert.True(File.Exists(Path.Combine(_testDir, "review", "board.png")));
        var refusal = await Run(new { action, source, output = "movie", input = new { mode = "avi" } });
        Assert.True(refusal.GetProperty("isError").GetBoolean());
        File.WriteAllText(Path.Combine(_testDir, source), """
            {"version":1,"width":1920,"height":1081,"fps":30,"shots":[{"key":"Test","length":1,"frames":{}}],"moments":[0]}
            """);
        AssertWireError(await Run(new { action, source, output = "movie" }), "RESOURCE_LIMIT");
        Assert.False(Directory.Exists(Path.Combine(_testDir, "movie")));
    }

    [Fact]
    public async Task MatrixPublishesCompletedNegativeEvidenceInsideRootOnly()
    {
        await StartServerAsync();
        await InitializeAsync();
        Task<JsonElement> Run(object request) => CallToolAsync("design", new { request });
        var guide = ParseToolResult(await Run(new { action = "guide", target = "matrix" }));
        const string source = "kit.matrix.json";
        const string action = "matrix";
        var manifest = guide.GetProperty("matrix").GetRawText()
            .Replace("BASE_PIN", new string('a', 64)).Replace("CURRENT_PIN", new string('b', 64));
        File.WriteAllText(Path.Combine(_testDir, source), manifest);
        AssertWireError(await Run(new { action, source = "../kit.matrix.json" }), "PATH_ESCAPE");
        AssertWireError(await Run(new { action, source, output = "sub/../review" }), "PATH_ESCAPE");
        var result = await Run(new { action, source, output = "review" });
        Assert.True(result.GetProperty("isError").GetBoolean());
        Assert.Contains("cue.p32.night.idle", result.GetRawText());
        Assert.True(File.Exists(Path.Combine(_testDir, "review", "index.html")));
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGPgZGBgAAAAKQAKuJp7QQAAAABJRU5ErkJggg==");
        Directory.CreateDirectory(Path.Combine(_testDir, "after"));
        File.WriteAllBytes(Path.Combine(_testDir, "after", "cue.png"), png);
        var mixed = System.Text.Json.Nodes.JsonNode.Parse(manifest)!;
        mixed["subjects"]!["cue"]!["sizes"]!["p32"] = System.Text.Json.Nodes.JsonNode.Parse("""{"width":1,"height":1}""");
        var pin = mixed["actual"]!["cue.p32.night.idle"]!;
        pin["sha256"] = Convert.ToHexStringLower(SHA256.HashData(png));
        pin["style"]!["gap"] = 3;
        File.WriteAllText(Path.Combine(_testDir, source), mixed.ToJsonString());
        var failure = await Run(new { action, source, output = "mixed" });
        AssertWireError(failure, "DESIGN_FAIL");
        Assert.Contains("matrix.style.gap", failure.GetRawText());
        Assert.Contains("matrix.missing", failure.GetRawText());
        Assert.True(File.Exists(Path.Combine(_testDir, "mixed", "index.json")));
        File.WriteAllText(Path.Combine(_testDir, source), manifest.Replace("cue.png", "../cue.png"));
        Assert.True((await Run(new { action, source, output = "unsafe" })).GetProperty("isError").GetBoolean());
        Assert.False(Directory.Exists(Path.Combine(_testDir, "unsafe")));
    }

    [Fact]
    public async Task WorkflowGuideSetupTraceAndConfinement()
    {
        await StartServerAsync();
        await InitializeAsync();
        Task<JsonElement> Run(object request) => CallToolAsync("design", new { request });
        var guide = ParseToolResult(await Run(new { action = "guide", target = "workflow" }));
        foreach (var (key, file) in new[] { ("requirements", "req.json"), ("workflow", "kit.workflow.json"), ("manifest", "assets.json") })
            File.WriteAllText(Path.Combine(_testDir, file), guide.GetProperty(key).GetRawText());
        var setup = ParseToolResult(await Run(new { action = "setup", source = "req.json" }));
        Assert.True(setup.GetProperty("cases")[0].GetProperty("pass").GetBoolean());
        Directory.CreateDirectory(Path.Combine(_testDir, "sub"));
        AssertWireError(await Run(new { action = "setup", source = "sub/../req.json" }), "PATH_ESCAPE");
        File.WriteAllText(Path.Combine(_testDir, "req.json"), """{"version":1,"tool":"agd","package":"old"}""");
        var mismatch = await Run(new { action = "setup", source = "req.json" });
        Assert.True(mismatch.GetProperty("isError").GetBoolean());
        Assert.Contains("Use package old", mismatch.GetRawText());
        const string source = "kit.workflow.json";
        var trace = ParseToolResult(await Run(new { action = "trace", source, target = "group:icons" }));
        Assert.Equal(1, trace.GetProperty("counts").GetProperty("missing").GetInt32());
        var engine = new DocumentEngine();
        File.WriteAllText(Path.Combine(_testDir, "mark.agd.json"), engine.ToJson(engine.CreateDocument("mark", 16, 16)));
        AssertWireError(await Run(new { action = "trace", source = "sub/../kit.workflow.json" }), "PATH_ESCAPE");
        AssertWireError(await Run(new { action = "stage", source, output = "../escape" }), "PATH_ESCAPE");
        AssertWireError(await Run(new { action = "stage", source, output = "sub/../review" }), "PATH_ESCAPE");
        Assert.False(Directory.Exists(Path.Combine(_testDir, "review")));
        AssertWireError(await Run(new { action = "setup", source = "../req.json" }), "PATH_ESCAPE");
        var stage = ParseToolResult(await Run(new { action = "stage", source, output = "review" }));
        var expected = stage.GetProperty("cases")[0].GetProperty("sha256").GetString();
        const string image = "review/asset-001.png";
        const string target = "icons.mark";
        AssertWireError(await Run(new { action = "link", source = "sub/../" + image, target, expected, output = "copy" }), "PATH_ESCAPE");
        AssertWireError(await Run(new { action = "link", source = image, target, expected, output = "sub/../copy" }), "PATH_ESCAPE");
        Assert.False(Directory.Exists(Path.Combine(_testDir, "copy")));
        ParseToolResult(await Run(new { action = "link", source = image, target, expected, output = "copy" }));
        Assert.True(File.Exists(Path.Combine(_testDir, "copy", "image.png")));
    }

    [Fact]
    public async Task DesignDeliveryDriftAndResourceLimitsBlockPublication()
    {
        await StartServerAsync();
        await InitializeAsync();
        const string source = "check.delivery.json";
        var a = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGPgZGBgAAAAKQAKuJp7QQAAAABJRU5ErkJggg==");
        var b = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGPgYGBgAAAAJQAJdWWCkwAAAABJRU5ErkJggg==");
        File.WriteAllBytes(Path.Combine(_testDir, "a.png"), a);
        File.WriteAllBytes(Path.Combine(_testDir, "b.png"), b);
        async Task Failure(int size, params string[] expected)
        {
            var recipe = new
            {
                version = 1,
                inputs = new
                {
                    a = new { file = "a.png", sha256 = Convert.ToHexStringLower(SHA256.HashData(a)) },
                    b = new { file = "b.png", sha256 = Convert.ToHexStringLower(SHA256.HashData(b)) }
                },
                comparisons = new { hover = new { reference = "a", actual = "b" } },
                outputs = new { icon = new { layers = new[] { new { input = "a" } }, widths = new[] { size } } }
            };
            File.WriteAllText(Path.Combine(_testDir, source), JsonSerializer.Serialize(recipe));
            var result = await CallToolAsync("design", new { request = new { action = "export", source, output = "site" } });
            Assert.True(result.GetProperty("isError").GetBoolean());
            Assert.False(Directory.Exists(Path.Combine(_testDir, "site")));
            foreach (var text in expected) Assert.Contains(text, result.GetRawText());
        }
        await Failure(32, "changedPixels", "hover");
        await Failure(4096, "RESOURCE_LIMIT");
    }

    [Fact]
    public async Task DesignDeliveryGuideIsConfinedAndStable()
    {
        await StartServerAsync();
        await InitializeAsync();
        Task<JsonElement> Run(object request) => CallToolAsync("design", new { request });
        var guide = ParseToolResult(await Run(new { action = "guide", target = "delivery" }));
        const string source = "site.delivery.json";
        var bytes = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAIAAAABCAYAAAD0In+KAAAAEUlEQVR4nGP8z8Dwn4GBgQEADQUCAOAHawIAAAAASUVORK5CYII=");
        File.WriteAllBytes(Path.Combine(_testDir, "mark.png"), bytes);
        File.WriteAllText(Path.Combine(_testDir, source), guide.GetProperty("recipe").GetRawText()
            .Replace("PIN", Convert.ToHexStringLower(SHA256.HashData(bytes))));
        var check = ParseToolResult(await Run(new { action = "check", source }));
        Assert.True((await Run(new { action = "export", source, output = "../escape" })).GetProperty("isError").GetBoolean());
        var export = ParseToolResult(await Run(new { action = "export", source, output = "site" }));
        Assert.Equal(check.GetProperty("revision").GetString(), export.GetProperty("revision").GetString());
        Assert.True(File.Exists(Path.Combine(_testDir, "site", "board.png")));
        Assert.True(File.Exists(Path.Combine(_testDir, "site", "index.html")));
        Assert.Contains("agd.raster-legibility.v1", export.GetRawText());
    }

    [Fact]
    public async Task DiscoverAndVerifyPackagedSkillsWithoutInitialize()
    {
        await StartServerAsync();
        var metadata = new Dictionary<string, object>
        {
            ["io.modelcontextprotocol/protocolVersion"] = "2026-07-28",
            ["io.modelcontextprotocol/clientInfo"] = new { name = "test", version = "1" },
            ["io.modelcontextprotocol/clientCapabilities"] = new { }
        };
        var info = (await SendRequestAsync("server/discover", new { _meta = metadata })).RootElement.GetProperty("result");
        Assert.True(info.GetProperty("capabilities").GetProperty("extensions").TryGetProperty("io.modelcontextprotocol/skills", out _));
        var skills = (await SendRequestAsync("skills/list", new { _meta = metadata })).RootElement.GetProperty("result").GetProperty("skills");
        Assert.Equal(DesignCatalog.Skills.Count, skills.GetArrayLength());
        foreach (var skill in skills.EnumerateArray())
        {
            var uri = skill.GetProperty("uri").GetString();
            var file = skill.GetProperty("resources")[0];
            var result = await SendRequestAsync("resources/read", new { _meta = metadata, uri });
            var content = result.RootElement.GetProperty("result").GetProperty("contents")[0];
            var bytes = content.TryGetProperty("text", out var text) ? Encoding.UTF8.GetBytes(text.GetString()!) :
                Convert.FromBase64String(content.GetProperty("blob").GetString()!);
            Assert.Equal("sha256:" + Convert.ToHexStringLower(SHA256.HashData(bytes)), file.GetProperty("digest").GetString());
            Assert.Contains(DesignCatalog.Skills[skill.GetProperty("frontmatter").GetProperty("name").GetString()!], Encoding.UTF8.GetString(bytes));
        }
    }

    [Fact]
    public async Task DesignWireRefusesDuplicatesAndExcessBeforeEffects()
    {
        await StartServerAsync();
        await InitializeAsync();
        foreach (var args in new[]
        {
            """{"request":{"action":"create","action":"guide"}}""",
            """{"request":{"action":"guide"},"request":{"action":"guide"}}""",
            "{\"request\":{\"action\":\"guide\"}" + new string(' ', 524288) + "}"
        })
            Assert.True((await SendRawToolCallAsync("design", args)).GetProperty("isError").GetBoolean());
        Assert.Empty(Directory.GetFiles(_testDir, "*.design.json"));
    }

    [Fact]
    public async Task DesignProjectGuideRunsInConfinedWorkspace()
    {
        await StartServerAsync();
        await InitializeAsync();
        Task<JsonElement> Run(object request) => CallToolAsync("design", new { request });
        var guide = ParseToolResult(await Run(new { action = "guide", target = "project" }));
        const string source = "ui.project.json";
        foreach (var (key, name) in new[] { ("project", source), ("design", "shop.design.json"), ("system", "common.system.json"), ("theme", "night.theme.json") })
            File.WriteAllText(Path.Combine(_testDir, name), guide.GetProperty(key).GetRawText());
        Assert.True((await Run(new { action = "build", source, output = "../escape" })).GetProperty("isError").GetBoolean());
        var first = ParseToolResult(await Run(new { action = "build", source, output = "first" }));
        var expected = first.GetProperty("revision").GetString();
        var diff = ParseToolResult(await Run(new { action = "diff", source, previous = "first", expected }));
        Assert.Equal(4, diff.GetProperty("counts").GetProperty("unchanged").GetInt32());
        var result = await Run(new
        {
            action = "capture",
            source = "first/controls.shop.idle.1x.png",
            compare = new[] { "first/controls.shop.hover.1x.png" },
            preview = true
        });
        Assert.True(result.GetProperty("isError").GetBoolean());
        Assert.Equal("image", result.GetProperty("content")[1].GetProperty("type").GetString());
        var missing = Path.Combine(_testDir, "first", "controls.shop.hover.1x.png");
        File.Delete(missing);
        var broken = await Run(new { action = "diff", source, previous = "first", expected });
        Assert.True(broken.GetProperty("isError").GetBoolean());
        Assert.Equal(1, broken.GetProperty("structuredContent").GetProperty("data").GetProperty("counts").GetProperty("damaged").GetInt32());
        Assert.False(File.Exists(missing));
        var theme = System.Text.Json.Nodes.JsonNode.Parse(guide.GetProperty("theme").GetRawText())!;
        theme["roles"]!["card.hover"]!["background"] = "ink.muted";
        File.WriteAllText(Path.Combine(_testDir, "night.theme.json"), theme.ToJsonString());
        var counts = ParseToolResult(await Run(new { action = "diff", source, previous = "first", expected })).GetProperty("counts");
        Assert.Equal(2, counts.GetProperty("changed").GetInt32());
        Assert.Equal(2, counts.GetProperty("unchanged").GetInt32());
    }

    [Fact]
    public async Task DesignWebGuideComparesOpaqueScreenshots()
    {
        await StartServerAsync();
        await InitializeAsync();
        var guide = ParseToolResult(await CallToolAsync("design", new { request = new { action = "guide", target = "web" } }));
        File.WriteAllBytes(Path.Combine(_testDir, "actual.png"), Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAIAAAABCAIAAAB7QOjdAAAAD0lEQVR4nGP8z8DAwMAAAAYIAQHLR3Z1AAAAAElFTkSuQmCC"));
        File.WriteAllBytes(Path.Combine(_testDir, "approved.png"), Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAIAAAABCAYAAAD0In+KAAAAEUlEQVR4nGP8z8Dwn4GBgQEADQUCAOAHawIAAAAASUVORK5CYII="));
        var result = await CallToolAsync("design", new { request = guide.GetProperty("request") });
        Assert.Equal("pass", ParseToolResult(result).GetProperty("verdict").GetString());
        Assert.Equal("image", result.GetProperty("content")[1].GetProperty("type").GetString());
    }

    [Fact]
    public async Task DesignMotionSharesPreviewAndGuardsOutputRoot()
    {
        await StartServerAsync();
        await InitializeAsync();
        const string source = "pulse.sprite.json";
        var input = JsonSerializer.SerializeToElement(DesignCatalog.Guide).GetProperty("sprite");
        var created = await CallToolAsync("design", new { request = new { action = "create", source, input } });
        if (OperatingSystem.IsLinux() && System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.X64)
        {
            Assert.True(ParseToolResult(created).GetProperty("saved").GetBoolean());
            var onion = await CallToolAsync("design", new { request = new { action = "onion", source, target = "idle.c" } });
            Assert.Equal("image", onion.GetProperty("content")[1].GetProperty("type").GetString());
        }
        else
        {
            Assert.True(created.GetProperty("isError").GetBoolean());
            Assert.False(File.Exists(Path.Combine(_testDir, source)));
        }
        var escape = new { action = "export", source, output = "../escape" };
        Assert.True((await CallToolAsync("design", new { request = escape })).GetProperty("isError").GetBoolean());
    }

    [Fact]
    public async Task DesignEditsKeepSourceAndRefuseStaleOrOutsideRequests()
    {
        await StartServerAsync();
        await InitializeAsync();
        const string source = "shop.design.json";
        var input = JsonSerializer.Deserialize<JsonElement>(DesignCatalog.Example);
        var result = ParseToolResult(await CallToolAsync("design", new { request = new { action = "create", source, input } }));
        var expected = result.GetProperty("revision").GetString();
        var request = new
        {
            action = "edit",
            source,
            expected,
            preview = true,
            edits = new[] { new { target = "shop.rescue.title", set = new { text = "New" } } }
        };
        var changed = await CallToolAsync("design", new { request });
        Assert.True(ParseToolResult(changed).GetProperty("saved").GetBoolean());
        Assert.Equal("image", changed.GetProperty("content")[1].GetProperty("type").GetString());
        StopServer();
        await StartServerAsync();
        await InitializeAsync();
        var reopened = ParseToolResult(await CallToolAsync("design", new { request = new { action = "inspect", source, target = "shop.rescue.title" } }));
        Assert.Equal("New", reopened.GetProperty("map")[0].GetProperty("value").GetString());
        Assert.Equal(ParseToolResult(changed).GetProperty("nativeSha256").GetString(), reopened.GetProperty("nativeSha256").GetString());
        Assert.True((await CallToolAsync("design", new { request })).GetProperty("isError").GetBoolean());
        var escape = new { action = "create", source = "../outside.design.json", input };
        Assert.True((await CallToolAsync("design", new { request = escape })).GetProperty("isError").GetBoolean());
        foreach (var state in new[] { "unknown", "default" })
        {
            var gate = await CallToolAsync("design", new
            {
                request = new
                {
                    action = "test",
                    source,
                    states = new[] { state },
                    widths = new[] { state == "default" ? 1 : 960 }
                }
            });
            Assert.True(gate.GetProperty("isError").GetBoolean());
            Assert.Equal(state == "default" ? "fail" : "incomplete",
                gate.GetProperty("structuredContent").GetProperty("data").GetProperty("verdict").GetString());
        }
    }
}
