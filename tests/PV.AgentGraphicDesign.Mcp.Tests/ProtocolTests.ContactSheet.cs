using System.Text.Json;
using SkiaSharp;
using Xunit;

namespace PV.AgentGraphicDesign.Mcp.Tests;

public partial class ProtocolTests
{
    [Fact]
    public async Task ContactSheet_MalformedSiblingGradientHasStructuredRefusal()
    {
        const string file = "mark.json";
        const string nodeId = "33333333-3333-3333-3333-333333333333";
        const string source = """
            {"version":1,"id":"11111111-1111-1111-1111-111111111111","name":"mark","revn":1,
             "canvas":{"width":64,"height":64},"root":{"type":"frame","id":"22222222-2222-2222-2222-222222222222",
             "width":64,"height":64,"children":[
               {"type":"rectangle","id":"33333333-3333-3333-3333-333333333333","width":16,"height":8,"order":"a0"},
               {"type":"rectangle","id":"44444444-4444-4444-4444-444444444444","width":8,"height":16,"order":"a1",
                "style":{"fill":{"gradient":{"type":"linear","stops":[null]}}}}]}}
            """;
        var path = Path.Combine(_testDir, file);
        await File.WriteAllTextAsync(path, source);
        await StartServerAsync();
        await InitializeAsync();
        var result = await CallToolAsync("render_contact_sheet", new
        {
            refs = new[] { new { document = file, nodeId } },
            sizes = new[] { 16 }
        });
        Assert.True(result.GetProperty("isError").GetBoolean());
        var report = result.GetProperty("structuredContent");
        Assert.False(report.GetProperty("ok").GetBoolean());
        Assert.Equal("PARSE_ERROR", report.GetProperty("error").GetProperty("code").GetString());
        var text = Assert.Single(result.GetProperty("content").EnumerateArray());
        Assert.True(JsonElement.DeepEquals(report, JsonElement.Parse(text.GetProperty("text").GetString()!)));
        Assert.DoesNotContain(_testDir, result.GetRawText());
        Assert.Equal(source, await File.ReadAllTextAsync(path));
        Assert.Equal(path, Assert.Single(Directory.EnumerateFileSystemEntries(_testDir)));
    }

    [Fact]
    public async Task ContactSheet_ClosedReferencesAndConditionsThroughStdio()
    {
        const string file = "mark#,one.json";
        const string nodeId = "33333333-3333-3333-3333-333333333333";
        var path = Path.Combine(_testDir, file);
        const string source = """
            {"version":1,"id":"11111111-1111-1111-1111-111111111111","name":"mark","revn":1,
             "canvas":{"width":128,"height":64},"tokens":{"colors":{"ink":"#cc0011"}},
             "root":{"id":"22222222-2222-2222-2222-222222222222","width":128,"height":64,
               "children":[{"id":"33333333-3333-3333-3333-333333333333","width":16,"height":8,
               "style":{"fill":{"tokenRef":"{ink}"}},"type":"rectangle"}],"type":"frame"}}
            """;
        await File.WriteAllTextAsync(path, source);
        await StartServerAsync();
        await InitializeAsync();
        using var list = await SendRequestAsync("tools/list", new { });
        var schema = list.RootElement.GetProperty("result").GetProperty("tools").EnumerateArray()
            .Single(t => t.GetProperty("name").GetString() == "render_contact_sheet").GetProperty("inputSchema");
        Assert.Contains(schema.GetProperty("required").EnumerateArray(), f => f.GetString() == "refs");
        var properties = schema.GetProperty("properties");
        Assert.False(properties.TryGetProperty("paths", out _));
        Assert.False(properties.GetProperty("refs").GetProperty("items").GetProperty("additionalProperties").GetBoolean());
        var caps = ParseToolResult(await CallToolAsync("get_capabilities", new { }));
        Assert.Equal(2048, caps.GetProperty("contactSheet").GetProperty("maxInlineSide").GetInt32());

        Task<JsonElement> Call(object args) => CallToolAsync("render_contact_sheet", args);
        var refs = new[] { new { document = file, nodeId, label = "A" }, new { document = file, nodeId, label = "B" } };
        var sheet = await Call(new { refs, sizes = new object[] { "native", 20 }, backgrounds = new[] { "checker", "#FFF" }, transpose = true, zoom = 3, labels = true });
        Assert.False(sheet.GetProperty("isError").GetBoolean(), sheet.ToString());
        var blocks = sheet.GetProperty("content");
        var report = sheet.GetProperty("structuredContent");
        Assert.True(JsonElement.DeepEquals(report, JsonElement.Parse(blocks[1].GetProperty("text").GetString()!)));
        var data = report.GetProperty("data");
        Assert.Equal(4, data.GetProperty("rows").GetInt32());
        Assert.Equal("#ffffff", data.GetProperty("conditions")[1].GetProperty("background").GetString());
        Assert.Equal("B", data.GetProperty("refs")[1].GetProperty("label").GetString());
        Assert.DoesNotContain(_testDir, data.GetRawText());
        var cells = data.GetProperty("cells");
        Assert.Equal(8, cells.GetArrayLength());
        using var png = SKBitmap.Decode(Convert.FromBase64String(blocks[0].GetProperty("data").GetString()!));
        Assert.Equal(data.GetProperty("width").GetInt32(), png.Width);
        var image = cells[0].GetProperty("image");
        Assert.Equal(48, image.GetProperty("width").GetInt32());
        Assert.Equal(24, image.GetProperty("height").GetInt32());
        Assert.Equal(new SKColor(204, 0, 17), png.GetPixel(image.GetProperty("x").GetInt32() + 2, image.GetProperty("y").GetInt32() + 2));
        var explicitList = await Call(new { refs, conditions = new[] { new { size = 16, zoom = 2, background = "rgb(0,0,0)", label = "small" } } });
        Assert.Equal("small", explicitList.GetProperty("structuredContent").GetProperty("data").GetProperty("conditions")[0].GetProperty("label").GetString());

        async Task Reject(object args, string code)
        {
            var failure = await Call(args);
            Assert.True(failure.GetProperty("isError").GetBoolean(), failure.ToString());
            Assert.Equal(code, failure.GetProperty("structuredContent").GetProperty("error").GetProperty("code").GetString());
            Assert.Single(failure.GetProperty("content").EnumerateArray());
            Assert.DoesNotContain(_testDir, failure.GetRawText());
        }
        await Reject(new { paths = file }, "INVALID_ARGUMENTS");
        await Reject(new { paths = file, refs }, "INVALID_ARGUMENTS");
        await Reject(new { refs = new[] { new { document = file, unexpected = 1 } } }, "INVALID_ARGUMENTS");
        await Reject(new { refs = new[] { new { document = file, nodeId = "bad" } } }, "INVALID_ARGUMENTS");
        await Reject(new { refs, conditions = new[] { new { size = 1, extra = 1 } } }, "INVALID_ARGUMENTS");
        await Reject(new { refs, conditions = new[] { new { size = 1 } }, zoom = 1 }, "INVALID_ARGUMENTS");
        await Reject(new { refs, zoom = "2" }, "INVALID_ARGUMENTS");
        await Reject(new { refs, cell = "128" }, "INVALID_ARGUMENTS");
        await Reject(new { refs, columns = "1" }, "INVALID_ARGUMENTS");
        await Reject(new { refs, gap = "8" }, "INVALID_ARGUMENTS");
        await Reject(new { refs, conditions = new object?[] { null } }, "INVALID_ARGUMENTS");
        await Reject(new { refs, conditions = new[] { new { size = 1, label = (string?)null } } }, "INVALID_ARGUMENTS");
        await Reject(new { refs = new[] { new { document = file, label = new string('x', 257) } } }, "INVALID_PROPERTY");
        var defaults = await Call(new { refs, columns = (int?)null, zoom = (int?)null });
        Assert.False(defaults.GetProperty("isError").GetBoolean());
        await Reject(new { refs, sizes = new[] { 2049 }, gap = 0 }, "INVALID_DIMENSIONS");
        await Reject(new { refs = new[] { new { document = "../outside" } } }, "PATH_ESCAPE");
        await Reject(new { refs = new[] { new { document = "asset.agd-pixels.json" } } }, "REFERENCE_KIND_UNSUPPORTED");
        await Reject(new { refs = new[] { new { document = "missing" } }, sizes = Enumerable.Repeat(16, 32), backgrounds = Enumerable.Repeat("checker", 32) }, "RESOURCE_LIMIT");
        Assert.Equal(source, await File.ReadAllTextAsync(path));
        Assert.Equal(path, Assert.Single(Directory.EnumerateFileSystemEntries(_testDir)));
    }
}
