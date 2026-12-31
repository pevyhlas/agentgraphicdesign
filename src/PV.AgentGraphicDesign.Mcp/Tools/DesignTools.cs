using System.ComponentModel;
using System.Text.Json;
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
    [Description("Use guide, schema, create, inspect, uses, preview, review, edit, check, test or export on .design.json. Compare reference screens with review. For .art.json and .sprite.json use create/inspect/edit/preview/export or onion on clip.frame. Inspect before edit; provide expected revision.")]
    public CallToolResult Design([Description("Object with action, source, optional target, expected, edits, preview, output, input, compare, widths, themes or states.")] JsonElement request, CancellationToken ct = default)
    {
        string Resolve(string path)
        {
            var result = paths.Confine(path);
            return result.Path ?? throw new DocumentEngineException(result.ErrorCode ?? "PATH_ESCAPE", "Unsafe design path.");
        }
        try
        {
            if (request.ValueKind == JsonValueKind.Object && request.EnumerateObject().Count() == 1 &&
                request.TryGetProperty("action", out var action) && action.ValueKind == JsonValueKind.String)
            {
                if (action.ValueEquals("guide")) return ToolResult.Success(DesignCatalog.Guide);
                if (action.ValueEquals("schema")) return ToolResult.Success(Core.Language.DesignSchema.Create());
            }
            var input = DesignService.ReadRequest(request.GetRawText());
            using var fonts = new SkiaTextMeasurer(new FontPolicy { SystemFonts = false });
            var result = new DesignService(fonts, renderer, Resolve, sheets: new SkiaContactSheetRenderer(renderer), reuse: BundledFonts).Run(input, ct);
            var response = input.Action is "check" or "test" or "review" && result.Report.Verdict != "pass"
                ? ToolResult.CompletedFailure("DESIGN_" + result.Report.Verdict.ToUpperInvariant(), "Design gate did not pass.", result.Report)
                : ToolResult.Success(result.Report);
            if (result.Thumbnail != null) response.Content.Add(ImageContentBlock.FromBytes(result.Thumbnail, "image/png"));
            return response;
        }
        catch (JsonException ex) { return ToolResult.Fail("DESIGN_INPUT", ex.Message); }
    }
}
