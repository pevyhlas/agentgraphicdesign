using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using PV.AgentGraphicDesign.Core;
using PV.AgentGraphicDesign.Core.Compiler;
using PV.AgentGraphicDesign.Core.Rendering;
using PV.AgentGraphicDesign.Skia;

namespace PV.AgentGraphicDesign.Mcp.Tools;

[McpServerToolType]
public sealed class DesignTools(PathConfinement paths, IRenderer renderer)
{
    private static readonly DesignReuse BundledFonts = new();
    [McpServerTool(Name = "design", Title = "Semantic Design")]
    [Description("Start with guide and target index. Use gallery with one compare design and fresh output for paired layout review. Use matrix on .matrix.json for contextual PNG comparisons. Use setup for requirements, trace/stage on .workflow.json, link for pinned PNG copies. Use check/export on .delivery.json for responsive images and comparisons, inspect/impact/build/diff on .project.json, capture for PNG regression. Use schema, create, inspect, uses, preview, review, edit, check, test or export on .design.json. For .art.json and .sprite.json use create/inspect/edit/preview/export or onion on clip.frame. Inspect before edit; provide expected revision.")]
    public CallToolResult Design([Description("Object with action, source, optional target, expected, previous, edits, preview, output, input, compare, widths, themes or states. Inspect, preview or edit design.assets.json with one target and optional theme. See guide project. Action film on .film.json supports review, avi, frames, master and assess. See guide film for shared artwork and viewing-size samples.")] JsonElement request, CancellationToken ct = default)
    {
        string Resolve(string path)
        {
            var result = paths.Confine(path);
            return result.Path ?? throw new DocumentEngineException(result.ErrorCode ?? "PATH_ESCAPE", "Unsafe design path.");
        }
        try
        {
            if (request.ValueKind == JsonValueKind.Object && request.EnumerateObject().Count() == 2 &&
                request.TryGetProperty("action", out var name) && name.ValueKind == JsonValueKind.String && name.ValueEquals("guide") &&
                request.TryGetProperty("target", out var topic) && topic.ValueKind == JsonValueKind.String)
                return ToolResult.Success(DesignCatalog.Topic(topic.GetString()));
            if (request.ValueKind == JsonValueKind.Object && request.EnumerateObject().Count() == 1 &&
                request.TryGetProperty("action", out var action) && action.ValueKind == JsonValueKind.String)
            {
                if (action.ValueEquals("guide")) return ToolResult.Success(DesignCatalog.Guide);
                if (action.ValueEquals("schema")) return ToolResult.Success(Core.Language.DesignSchema.Create());
            }
            var input = DesignService.ReadRequest(request.GetRawText());
            using var fonts = new SkiaTextMeasurer(new FontPolicy { SystemFonts = false });
            CallToolResult Response(DesignReport report) =>
                (input.Action is "setup" or "check" or "test" or "review" or "capture" or "diff" or "matrix" or "gallery" or "film" ||
                 input.Source.EndsWith(".delivery.json", StringComparison.Ordinal)) && report.Verdict != "pass"
                    ? ToolResult.CompletedFailure("DESIGN_" + report.Verdict.ToUpperInvariant(), "Design gate did not pass.", report)
                    : ToolResult.Success(report);
            // Measure both structured content and the escaped text copy before publishing.
            CallToolResult? prepared = null;
            int Measure(DesignReport report) =>
                JsonSerializer.SerializeToUtf8Bytes(prepared = Response(report), McpJsonUtilities.DefaultOptions).Length;
            var result = new DesignService(fonts, renderer, Resolve, sheets: new SkiaContactSheetRenderer(renderer),
                reuse: BundledFonts, galleryResponseBytes: Measure).Run(input, ct);
            var response = prepared ?? Response(result.Report);
            if (result.Thumbnail != null) response.Content.Add(ImageContentBlock.FromBytes(result.Thumbnail, "image/png"));
            return response;
        }
        catch (JsonException ex) { return ToolResult.Fail("DESIGN_INPUT", ex.Message); }
    }
}
