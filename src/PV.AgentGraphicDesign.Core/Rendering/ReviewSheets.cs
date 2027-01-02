using System.Text.Json;
using System.Text.Json.Nodes;
using PV.AgentGraphicDesign.Core.Assets;
using PV.AgentGraphicDesign.Core.Documents;
using PV.AgentGraphicDesign.Core.Layout;
using PV.AgentGraphicDesign.Core.Paths;
using PV.AgentGraphicDesign.Core.Platform;

namespace PV.AgentGraphicDesign.Core.Rendering;

internal sealed record SheetOutput(byte[] Png, JsonObject Report);

internal interface ISheetSession : IRenderSession
{
    ITextMeasurer CreateMeasurer(FontPolicy policy);
    MatrixResult Matrix(MatrixSheet plan, SheetViews views, ContactSheetOptions options, CancellationToken ct);
    ContactSheetResult Grid(ContactSheetLayout layout, SheetViews views, ContactSheetOptions options, CancellationToken ct);
}

/// <summary>One read and one sequential session per call. No document store.</summary>
internal sealed class ReviewSheets(IRenderer renderer, IReferenceReader? reader = null, Action? onCopy = null)
{
    internal const int InlineLimit = 2048;
    private const int MaxOutputBytes = 64 * 1024 * 1024;
    internal const int MaxReportBytes = 4 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public async Task<SheetOutput> RenderAsync(IReadOnlyList<AssetReference> refs, ContactSheetOptions options,
        SheetCondition[]? conditions, bool transpose, string baseDirectory, string? destination, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (refs.Count == 0 || refs.Any(r => string.IsNullOrWhiteSpace(r.DocumentPath)))
            throw SheetConditions.Invalid("Expected a non-empty document path for each reference");
        if (conditions is not null && options.Columns is not null || conditions is null && transpose)
            throw SheetConditions.Invalid("Columns require a grid and transpose requires conditions");
        var grid = conditions is null ? ContactSheetLayout.Compute(refs.Count, options) : null;
        if (grid is not null)
            CheckInline(grid.Width, grid.Height);
        else
        {
            if (refs.Count > MatrixSheet.MaxReferences || conditions!.Length > MatrixSheet.MaxConditions)
                throw SheetConditions.Limit();
            MatrixSheet.CheckCells(refs.Count * conditions.Length);
        }
        var inputs = await (reader ?? new ReferenceReader()).ReadAsync(refs, options.FontDirectories, baseDirectory, ct);
        if (destination is not null)
        {
            if (inputs.References.Any(r => AssetPaths.Overlaps(destination, r.Source.FullPath)) ||
                inputs.Fonts.Directories.Any(directory => AssetPaths.Overlaps(destination, directory)) ||
                inputs.Fonts.Entries.Any(e => AssetPaths.Overlaps(destination, e.Path)))
                throw SheetConditions.Invalid("The output must be separate from sheet inputs");
            if (PlatformProfile.Current.GateAdmits(PlatformCapability.AssetPipeline))
                AssetPaths.Inspect(destination, false, false, PlatformCapability.AssetPipeline, ct);
        }
        using var session = renderer.OpenSession(inputs.Fonts, ct);
        if (session is not ISheetSession sheets)
            throw new DocumentEngineException("RENDER_FAILED", "Renderer lacks sheet support");
        options = options with { FontDirectories = [] };
        var views = new SheetViews(inputs, sheets, options.FontPolicy, onCopy, ct);
        byte[] png;
        JsonObject report;
        if (grid is not null)
        {
            var result = sheets.Grid(grid, views, options, ct);
            png = result.Data;
            report = BoundedNode(new
            {
                grid.Width,
                grid.Height,
                grid.Columns,
                grid.Rows,
                grid.CellSize,
                grid.Gap,
                options.Labels,
                size = png.Length,
                result.MimeType,
                cells = result.Cells.Select(c => new
                {
                    c.Index,
                    c.Label,
                    source = inputs.References[c.Index].Source.OutputPath,
                    c.Column,
                    c.Row,
                    cell = Box(c.Cell),
                    image = Box(c.Image)
                })
            }).AsObject();
            // Plain document grids have frozen response bytes. New node grids need crop identity.
            if (refs.Any(r => r.NodeId.HasValue))
                report["refs"] = BoundedNode(inputs.References.Select((r, i) => new
                {
                    document = r.Source.OutputPath,
                    documentSha256 = r.Source.Sha256,
                    r.Reference.NodeId,
                    diagnostics = views.Measurements[i].Diagnostics.Concat(result.Diagnostics[i])
                }));
        }
        else
        {
            var plan = MatrixSheet.Plan(views.References, conditions!, new(options.CellSize, options.Gap,
                options.Labels, transpose, options.Background ?? ContactSheetOptions.DefaultBackground));
            CheckInline(plan.Width, plan.Height);
            var result = sheets.Matrix(plan, views, options, ct);
            png = result.Png;
            report = BoundedNode(new
            {
                plan.Width,
                plan.Height,
                plan.Columns,
                plan.Rows,
                plan.Options.Gap,
                plan.Options.Labels,
                plan.Options.Background,
                transpose,
                size = png.Length,
                mimeType = "image/png",
                refs = inputs.References.Select((r, i) => new
                {
                    document = r.Source.OutputPath,
                    documentSha256 = r.Source.Sha256,
                    r.Reference.NodeId,
                    plan.References[i].Label,
                    plan.References[i].Width,
                    plan.References[i].Height,
                    diagnostics = views.Measurements[i].Diagnostics
                }),
                conditions = plan.Conditions.Select(c => new
                {
                    size = c.Edge is int edge ? (object)edge : c.Size == SheetSize.Native ? "native" : "fit",
                    c.Background,
                    c.Zoom,
                    c.Label
                }),
                cells = plan.Cells.Select((c, i) => new
                {
                    c.Reference,
                    c.Condition,
                    c.Row,
                    c.Column,
                    cell = Box(c.Cell),
                    image = Box(c.Image),
                    c.RenderWidth,
                    c.RenderHeight,
                    c.Zoom,
                    diagnostics = result.Diagnostics[i]
                })
            }).AsObject();
        }
        if (destination is not null)
            report.Insert(0, "path", ReferenceReader.RelativePath(baseDirectory, destination));
        if (png.Length > MaxOutputBytes)
            throw TooLarge();
        if (destination is not null || grid is not null)
        {
            using var final = new ReportBuffer();
            JsonSerializer.Serialize(final, report, Json);
        }
        ct.ThrowIfCancellationRequested();
        return new(png, report);

        void CheckInline(int width, int height)
        {
            if (destination is null && (width > InlineLimit || height > InlineLimit))
                throw new DocumentEngineException(EngineErrors.InvalidDimensions, $"Effective contact sheet dimensions cannot exceed {InlineLimit}; got {width}x{height}");
        }
    }

    private static DocumentEngineException TooLarge() => new("OUTPUT_TOO_LARGE", "Contact sheet exceeds the output limit");

    // Stream repeated diagnostics into a bounded buffer before materializing the two MCP copies.
    internal static JsonNode BoundedNode(object content)
    {
        using var buffer = new ReportBuffer();
        JsonSerializer.Serialize(buffer, content, Json);
        return JsonNode.Parse(buffer.GetBuffer().AsSpan(0, (int)buffer.Length))!;
    }

    private sealed class ReportBuffer : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count)
        {
            if (Length + count > MaxReportBytes)
                throw TooLarge();
            base.Write(buffer, offset, count);
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (Length + buffer.Length > MaxReportBytes)
                throw TooLarge();
            base.Write(buffer);
        }
    }
    private static object Box(PixelBox box) => new { box.X, box.Y, box.Width, box.Height };
}

/// <summary>Plan on borrowed geometry. Group visits by captured document and crop, never by label.</summary>
internal sealed class SheetViews
{
    private readonly ReferenceInputs _inputs;
    private readonly Action? _onCopy;
    private readonly CancellationToken _ct;
    private readonly int[] _first;
    private int _current = -1;
    private Document? _snapshot;
    internal SheetReference[] References { get; }
    internal TransientMeasurement[] Measurements { get; }
    internal int[] Order { get; }

    internal SheetViews(ReferenceInputs inputs, ISheetSession session, FontPolicy policy,
        Action? onCopy, CancellationToken ct)
    {
        _inputs = inputs;
        _onCopy = onCopy;
        _ct = ct;
        var refs = inputs.References;
        References = new SheetReference[refs.Length];
        Measurements = new TransientMeasurement[refs.Length];
        _first = new int[refs.Length];
        var engine = new DocumentEngine(measurerFactory: session.CreateMeasurer);
        var groups = Enumerable.Range(0, refs.Length).GroupBy(i => (refs[i].Source.FullPath, refs[i].Reference.NodeId));
        var order = new List<int>(refs.Length);
        foreach (var group in groups)
        {
            ct.ThrowIfCancellationRequested();
            var first = group.First();
            var doc = refs[first].Source.Document;
            var width = doc.Canvas.Width;
            var height = doc.Canvas.Height;
            var measurement = new TransientMeasurement(null, []);
            if (group.Key.NodeId is Guid id)
            {
                var node = DocumentIndex.Build(doc).Find(id) ??
                    throw new DocumentEngineException(EngineErrors.NodeNotFound, $"Node not found: {id}");
                measurement = engine.MeasureTransient(TransientDocumentBuilder.Isolate(doc, node), id,
                    policy with { StrictFonts = false }, ct);
                if (measurement.Bounds is not { Width: > 0, Height: > 0 } bounds)
                    throw new DocumentEngineException(EngineErrors.NodeNoBounds, $"Node {id} has no visible bounds to export");
                width = bounds.Width;
                height = bounds.Height;
            }
            foreach (var i in group)
            {
                _first[i] = first;
                Measurements[i] = measurement;
                References[i] = new(width, height, doc.Name, refs[i].Reference.Label);
                order.Add(i);
            }
        }
        Order = order.ToArray();
    }

    internal Document Prepare(int index)
    {
        _ct.ThrowIfCancellationRequested();
        var first = _first[index];
        if (first == _current)
            return _snapshot!;
        _snapshot = null;
        var item = _inputs.References[first];
        var id = item.Reference.NodeId;
        var builder = new TransientDocumentBuilder((_, _, _, _) => Measurements[first], _ =>
        {
            var snapshot = item.Source.Snapshot();
            _onCopy?.Invoke();
            return snapshot;
        });
        _snapshot = builder.Build(item.Source.Document, id, id is null ? TransientCrop.Canvas : TransientCrop.Ink,
            cancellationToken: _ct).Document;
        _current = first;
        return _snapshot;
    }
}
