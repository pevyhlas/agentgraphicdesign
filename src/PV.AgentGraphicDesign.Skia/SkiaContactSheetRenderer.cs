using PV.AgentGraphicDesign.Core;
using PV.AgentGraphicDesign.Core.Documents;
using PV.AgentGraphicDesign.Core.Lint;
using PV.AgentGraphicDesign.Core.Rendering;
using PV.AgentGraphicDesign.Skia.TextShaping;
using SkiaSharp;

namespace PV.AgentGraphicDesign.Skia;

/// <summary>
/// Composes documents into one PNG grid. Every tile goes through the shared
/// <see cref="IRenderer"/> at the scale that aspect-fits its canvas into the cell, so
/// resource limits, token resolution, and fonts behave exactly as in a normal export.
/// Labels are drawn through <see cref="TextShapingService"/>, the renderer's own text path.
/// </summary>
public sealed class SkiaContactSheetRenderer : IContactSheetRenderer
{
    public const double LabelFontSize = 12;
    public const int LabelPadding = 2;
    private const int MaxLabelCharacters = 256;
    private const string LabelEllipsis = "…";
    private const string DarkLabelColor = "#1f2937";
    private const string LightLabelColor = "#f3f4f6";

    private readonly IRenderer _renderer;

    public SkiaContactSheetRenderer() : this(new SkiaRenderer())
    {
    }

    public SkiaContactSheetRenderer(IRenderer renderer)
    {
        ArgumentNullException.ThrowIfNull(renderer);
        _renderer = renderer;
    }

    public ContactSheetResult Render(
        IReadOnlyList<ContactSheetEntry> entries,
        ContactSheetOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        var layout = ContactSheetLayout.Compute(entries.Count, options);
        if (layout.Width > SkiaRenderer.MaxDimension || layout.Height > SkiaRenderer.MaxDimension ||
            (long)layout.Width * layout.Height > SkiaRenderer.MaxPixelCount)
        {
            throw new DocumentEngineException(EngineErrors.InvalidDimensions,
                $"Contact sheet dimensions exceed the renderer limit; got {layout.Width}x{layout.Height}");
        }

        var cells = layout.Cells(entries);
        var data = Compose(layout.Width, layout.Height, options.Background ?? ContactSheetOptions.DefaultBackground,
            options.Labels ? FontResolutionOptions.From(options.FontPolicy) : null, cells.Count,
            (canvas, shaping, color, i) =>
            {
                DrawTile(canvas, entries[i], cells[i], options, _renderer.Render, cancellationToken);
                if (shaping is not null)
                    DrawLabel(canvas, shaping, entries[i].Label, layout.LabelBox(i), color, cancellationToken);
            }, cancellationToken);

        return new ContactSheetResult
        {
            Data = data,
            MimeType = "image/png",
            Layout = layout,
            Cells = cells
        };
    }

    internal static ContactSheetResult RenderGrid(ContactSheetLayout layout, SheetViews views, IRenderSession session,
        ContactSheetOptions options, FontDirectoryCatalog catalog, CancellationToken ct)
    {
        var cells = views.References.Select((r, i) =>
        {
            var box = layout.CellBox(i);
            var label = r.Label is null ? r.Name : MatrixSheet.CleanLabel(r.Label, true);
            return new ContactSheetCell(i, label, i % layout.Columns, i / layout.Columns, box,
                ContactSheetLayout.Fit(r.Width, r.Height, box));
        }).ToArray();
        var diagnostics = new IReadOnlyList<RenderDiagnostic>[cells.Length];
        var data = Compose(layout.Width, layout.Height, options.Background ?? ContactSheetOptions.DefaultBackground,
            options.Labels ? FontResolutionOptions.From(options.FontPolicy) : null, cells.Length,
            (canvas, shaping, color, visit) =>
            {
                var i = views.Order[visit];
                var entry = new ContactSheetEntry(views.Prepare(i), cells[i].Label);
                diagnostics[i] = DrawTile(canvas, entry, cells[i], options, session.Render, ct);
                if (shaping is not null)
                    DrawLabel(canvas, shaping, entry.Label, layout.LabelBox(i), color, ct);
            }, ct, catalog);
        return new ContactSheetResult { Data = data, MimeType = "image/png", Layout = layout, Cells = cells, Diagnostics = diagnostics };
    }

    private static byte[] Compose(int width, int height, string ground, FontResolutionOptions? labels,
        int count, Action<SKCanvas, TextShapingService?, SKColor, int> draw, CancellationToken ct,
        FontDirectoryCatalog? catalog = null)
    {
        ct.ThrowIfCancellationRequested();
        var background = ParseColor(ground);
        var color = ToSkColor(ParseColor(background.Luminance > 0.35 ? DarkLabelColor : LightLabelColor));
        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul))
            ?? throw new DocumentEngineException("RENDER_FAILED", $"Unable to allocate {width}x{height} contact sheet");
        var canvas = surface.Canvas;
        canvas.Clear(ToSkColor(background));
        using var shaping = labels is null ? null : catalog is null
            ? new TextShapingService(labels) : new TextShapingService(labels, catalog);
        for (var i = 0; i < count; i++)
        {
            ct.ThrowIfCancellationRequested();
            draw(canvas, shaping, color, i);
        }
        ct.ThrowIfCancellationRequested();
        using var image = surface.Snapshot();
        using var encoded = image.Encode(SKEncodedImageFormat.Png, 100)
            ?? throw new DocumentEngineException("RENDER_FAILED", "Unable to encode the contact sheet as PNG");
        ct.ThrowIfCancellationRequested();
        return encoded.ToArray();
    }

    // The caller owns the session and prepares one canvas or isolated node per reference.
    // Reference-major traversal allows the current view to be released even when transposed.
    internal static MatrixResult RenderMatrix(MatrixSheet plan, Func<int, Document> prepare, IRenderSession session,
        bool systemFonts, bool strictFonts, CancellationToken ct, int[]? order = null)
    {
        Document? current = null;
        var diagnostics = new IReadOnlyList<RenderDiagnostic>[plan.Cells.Length];
        var labels = plan.Options.Labels ? new FontResolutionOptions { SystemFonts = false } : null;
        var data = Compose(plan.Width, plan.Height, plan.Options.Background, labels, plan.Cells.Length,
            (canvas, shaping, color, visit) =>
            {
                var count = plan.Conditions.Length;
                var i = order is null ? visit : order[visit / count] * count + visit % count;
                var cell = plan.Cells[i];
                var source = plan.References[cell.Reference];
                var condition = plan.Conditions[cell.Condition];
                current ??= prepare(cell.Reference);
                if (current.Canvas.Width != source.Width || current.Canvas.Height != source.Height)
                    throw new DocumentEngineException("RENDER_FAILED", "Prepared viewport differs from the planned size");
                var options = new RenderOptions
                {
                    Scale = cell.Scale,
                    Format = RenderFormat.Rgba8,
                    Background = condition.Background is null ? null : "#00000000",
                    SystemFonts = systemFonts,
                    StrictFonts = strictFonts
                };
                diagnostics[i] = DrawMatrixTile(canvas, current, session, options, cell, condition.Background, ct);
                if (cell.Condition == plan.Conditions.Length - 1) current = null;
                if (shaping is not null)
                {
                    var box = cell.Cell;
                    var band = new PixelBox(box.X, box.Bottom, box.Width / 2, ContactSheetLayout.LabelHeight);
                    DrawLabel(canvas, shaping, source.Label!, band, color, ct, matrix: true);
                    DrawLabel(canvas, shaping, condition.Label!, band with { X = band.Right, Width = box.Width - band.Width },
                        color, ct, matrix: true);
                }
            }, ct);
        return new MatrixResult(plan, data, diagnostics);
    }

    private static IReadOnlyList<RenderDiagnostic> DrawMatrixTile(SKCanvas canvas, Document document,
        IRenderSession session, RenderOptions options, MatrixCell cell, string? ground, CancellationToken ct)
    {
        RenderResult result;
        RgbaImage pixels;
        try
        {
            ct.ThrowIfCancellationRequested();
            result = session.Render(document, options, ct);
            ct.ThrowIfCancellationRequested();
            pixels = RgbaImage.FromRender(result);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            throw new DocumentEngineException("RENDER_FAILED", $"Cannot render matrix cell ({cell.Row}, {cell.Column})");
        }
        if (pixels.Width != cell.RenderWidth || pixels.Height != cell.RenderHeight)
            throw new DocumentEngineException("RENDER_FAILED", "Rendered matrix tile differs from the planned size");

        var box = cell.Cell;
        if (ground is not null)
        {
            using var paint = new SKPaint { Color = ground == "checker" ? SKColors.White : SKColor.Parse(ground) };
            canvas.DrawRect(box.X, box.Y, box.Width, box.Height, paint);
            if (ground == "checker")
            {
                paint.Color = SKColor.Parse("#d4d4d8");
                var step = 4 * cell.Zoom;
                for (var y = 0; y < box.Height; y += step)
                {
                    ct.ThrowIfCancellationRequested();
                    for (var x = y / step % 2 == 0 ? step : 0; x < box.Width; x += 2 * step)
                        canvas.DrawRect(box.X + x, box.Y + y, Math.Min(step, box.Width - x), Math.Min(step, box.Height - y), paint);
                }
            }
        }
        using var tile = SKImage.FromPixelCopy(new SKImageInfo(pixels.Width, pixels.Height,
            SKColorType.Rgba8888, SKAlphaType.Unpremul), pixels.Pixels.Span)
            ?? throw new DocumentEngineException("RENDER_FAILED", "Cannot copy matrix tile");
        var image = cell.Image;
        canvas.DrawImage(tile, SKRect.Create(image.X, image.Y, image.Width, image.Height),
            new SKSamplingOptions(SKFilterMode.Nearest, SKMipmapMode.None));
        return result.Diagnostics;
    }

    private static IReadOnlyList<RenderDiagnostic> DrawTile(SKCanvas canvas, ContactSheetEntry entry, ContactSheetCell cell, ContactSheetOptions options,
        Func<Document, RenderOptions, CancellationToken, RenderResult> render, CancellationToken cancellationToken)
    {
        var document = entry.Document;
        var target = cell.Image;
        var scale = Math.Min(target.Width / document.Canvas.Width, target.Height / document.Canvas.Height);
        scale = Math.Min(scale, SkiaRenderer.MaxScale);

        RenderResult rendered;
        try
        {
            rendered = render(document, new RenderOptions
            {
                Scale = scale,
                Format = RenderFormat.Png,
                FontDirectories = options.FontDirectories,
                SystemFonts = options.SystemFonts,
                StrictFonts = options.StrictFonts
            }, cancellationToken);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            throw new DocumentEngineException("RENDER_FAILED",
                $"Cannot render '{entry.Label}' into a {target.Width}x{target.Height} cell: {ex.Message}");
        }

        using var tile = SKImage.FromEncodedData(rendered.Data)
            ?? throw new DocumentEngineException("RENDER_FAILED", $"Cannot decode the rendered tile for '{entry.Label}'");
        var destination = new SKRect(target.X, target.Y, target.Right, target.Bottom);
        canvas.DrawImage(tile, destination, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None));
        return rendered.Diagnostics;
    }

    internal static void DrawLabel(
        SKCanvas canvas,
        TextShapingService shaping,
        string label,
        PixelBox box,
        SKColor color,
        CancellationToken cancellationToken,
        bool matrix = false)
    {
        if (box.Width <= 0 || box.Height <= 0)
            return;

        var options = new TextShapingOptions { FontSize = LabelFontSize, FontWeight = 400 };
        var width = box.Width - 2 * LabelPadding;
        var shaped = matrix ? FitMatrixLabel(shaping, label, options, width, cancellationToken)
            : FitLabel(shaping, Sanitize(label), options, width, cancellationToken);
        if (shaped is null || shaped.Glyphs.Count == 0)
            return;

        using var paint = new SKPaint { Color = color, IsAntialias = true, Style = SKPaintStyle.Fill };
        canvas.Save();
        try
        {
            canvas.ClipRect(new SKRect(box.X, box.Y, box.Right, box.Bottom));
            canvas.Translate(box.X + (box.Width - shaped.TotalWidth) / 2f, box.Y + (box.Height - shaped.Height) / 2f);
            shaping.DrawShapedText(canvas, shaped, options, paint, cancellationToken);
        }
        finally
        {
            canvas.Restore();
        }
    }

    // Core has already bounded and sanitized these labels. Search scalar boundaries, not UTF-16 halves.
    private static ShapedText? FitMatrixLabel(TextShapingService shaping, string label, TextShapingOptions options,
        int width, CancellationToken ct)
    {
        if (label.Length == 0) return null;
        var full = shaping.ShapeText(label, options, ct);
        if (full.TotalWidth <= width) return full;
        var ends = new List<int> { 0 };
        foreach (var rune in label.EnumerateRunes())
            ends.Add(ends[^1] + rune.Utf16SequenceLength);
        ShapedText? best = null;
        int left = 0, right = ends.Count - 2;
        while (left <= right)
        {
            var mid = (left + right) / 2;
            var candidate = shaping.ShapeText(label[..ends[mid]].TrimEnd() + LabelEllipsis, options, ct);
            if (candidate.TotalWidth > width) right = mid - 1;
            else
            {
                best = candidate;
                left = mid + 1;
            }
        }
        return best;
    }

    /// <summary>Shapes the label, trimming it with an ellipsis until it fits the cell width.</summary>
    private static ShapedText? FitLabel(
        TextShapingService shaping,
        string label,
        TextShapingOptions options,
        int maxWidth,
        CancellationToken cancellationToken)
    {
        if (label.Length == 0 || maxWidth <= 0)
            return null;

        var shaped = shaping.ShapeText(label, options, cancellationToken);
        var length = label.Length;
        while (shaped.TotalWidth > maxWidth && length > 1)
        {
            length--;
            shaped = shaping.ShapeText(label[..length].TrimEnd() + LabelEllipsis, options, cancellationToken);
        }

        return shaped.TotalWidth > maxWidth ? null : shaped;
    }

    private static string Sanitize(string label)
    {
        var chars = label.Select(c => char.IsControl(c) ? ' ' : c).ToArray();
        var cleaned = new string(chars).Trim();
        return cleaned.Length > MaxLabelCharacters ? cleaned[..MaxLabelCharacters] : cleaned;
    }

    private static SrgbColor ParseColor(string value) =>
        SrgbColor.TryParse(value, out var color)
            ? color
            : throw new DocumentEngineException(EngineErrors.InvalidProperty, $"Invalid color: '{value}'");

    private static SKColor ToSkColor(SrgbColor color) => new(
        (byte)Math.Round(color.R * 255),
        (byte)Math.Round(color.G * 255),
        (byte)Math.Round(color.B * 255),
        (byte)Math.Round(color.A * 255));
}
