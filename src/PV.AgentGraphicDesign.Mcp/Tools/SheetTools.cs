using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using PV.AgentGraphicDesign.Core;
using PV.AgentGraphicDesign.Core.Rendering;

namespace PV.AgentGraphicDesign.Mcp.Tools;

/// <summary>Resolving the sheet tool must never construct the document store.</summary>
[McpServerToolType]
public sealed class SheetTools(PathConfinement confinement, IRenderer renderer)
{
    [System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
    public sealed record SheetRef(string Document, string? NodeId = null, string? Label = null);

    [McpServerTool(Title = "Compare Vector References", ReadOnly = true)]
    [Description("Render confined vector references to a PNG grid or size/background matrix, at most 2048 px per side. Use conditions or sizes/backgrounds/zoom. EXPERIMENTAL.")]
    public async Task<CallToolResult> RenderContactSheet(
        [Description("Ordered {document, nodeId?, label?} references (matrix: 64, grid: 256)")] SheetRef[] refs,
        [Description("Grid columns (default: ceil(sqrt(count)), max: 256)")] int? columns = null,
        [Description("Square cell size in pixels (default: 128, range 8-2048)")] int cell = ContactSheetOptions.DefaultCellSize,
        [Description("Print each document's name under its cell")] bool labels = false,
        [Description("Comma-separated confined font directories for tiles and grid labels")] string? fontDirs = null,
        [Description("Allow host-installed fonts for families that the font directories and bundled Inter do not provide (default: true)")] bool systemFonts = true,
        [Description("Fail a tile with FONT_NOT_FOUND when a font family cannot be resolved instead of substituting bundled Inter")] bool strictFonts = false,
        [Description("Up to 32 {size, background?, zoom?, label?} objects. Exclusive with shorthand")] JsonElement[]? conditions = null,
        [Description("Shorthand sizes: native, fit or integer edges 1–4096")] JsonElement[]? sizes = null,
        [Description("Shorthand grounds: opaque CSS colours, checker or null for source")] string?[]? backgrounds = null,
        [Description("Shorthand integer magnification 1–16")] int? zoom = null,
        [Description("Put references in columns instead of rows")] bool transpose = false,
        [Description("Spacing around cells in pixels")] int gap = ContactSheetOptions.DefaultGap,
        [Description("Sheet colour, opaque for matrices")] string? background = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (refs is null || refs.Length == 0)
            return ToolResult.Fail(EngineErrors.InvalidArguments, "Expected at least one reference");
        if (refs.Length > ContactSheetLayout.MaxEntries)
            return ToolResult.Fail(EngineErrors.InvalidArguments, "At most 256 documents can be placed on one contact sheet");
        if (cell < ContactSheetOptions.MinCellSize || cell > ReviewSheets.InlineLimit)
        {
            return ToolResult.Fail(EngineErrors.InvalidProperty,
                $"Cell size must be between {ContactSheetOptions.MinCellSize} and {ReviewSheets.InlineLimit}");
        }
        if (columns is < 1 or > ContactSheetLayout.MaxColumns)
        {
            return ToolResult.Fail(EngineErrors.InvalidProperty,
                $"Columns must be between 1 and {ContactSheetLayout.MaxColumns}");
        }

        try
        {
            var views = SheetConditions.Expand(refs.Length, conditions, sizes, backgrounds, zoom);
            var references = new List<AssetReference>(refs.Length);
            foreach (var item in refs)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (item is null || string.IsNullOrWhiteSpace(item.Document))
                    return ToolResult.Fail(EngineErrors.InvalidArguments, "Expected a vector document path");
                var confined = confinement.Confine(item.Document);
                if (!confined.Success)
                    return ToolResult.Fail(EngineErrors.PathEscape, "Reference must be within the working directory");
                Guid? node = null;
                if (item.NodeId is { } id)
                {
                    if (id.Length != 36 || !Guid.TryParseExact(id, "D", out var guid))
                        return ToolResult.Fail(EngineErrors.InvalidArguments, "Expected a canonical node GUID");
                    node = guid;
                }
                references.Add(new(confined.Path!, node, item.Label));
            }
            var (fontDirectories, fontError) = DocumentTools.ConfineFontDirectories(confinement, fontDirs);
            if (fontError is not null)
                return fontError;
            var options = new ContactSheetOptions
            {
                Columns = columns,
                CellSize = cell,
                Labels = labels,
                Gap = gap,
                Background = background,
                FontDirectories = fontDirectories,
                SystemFonts = systemFonts,
                StrictFonts = strictFonts
            };
            var result = await new ReviewSheets(renderer).RenderAsync(references, options, views, transpose,
                confinement.WorkingDirectory, null, cancellationToken);
            var response = ToolResult.Success(result.Report);
            response.Content.Insert(0, ImageContentBlock.FromBytes(result.Png, "image/png"));
            return response;
        }
        catch (Exception ex) when (ToolResult.IsExpectedException(ex))
        {
            return ToolResult.FromException(ex, "RENDER_FAILED");
        }
    }
}
