using System.Collections.Immutable;
using System.Text;

namespace PV.AgentGraphicDesign.Core.Rendering;

// Prepared viewport metadata only. A plan must not retain an entire batch of transient documents.
internal sealed record SheetReference(double Width, double Height, string Name, string? Label = null);

internal enum SheetSize { Native, Fit, Edge }

internal sealed record SheetCondition(SheetSize Size, int? Edge = null, string? Background = null,
    int Zoom = 1, string? Label = null);

internal sealed record MatrixSheetOptions(int FitSize = ContactSheetOptions.DefaultCellSize,
    int Gap = ContactSheetOptions.DefaultGap, bool Labels = false, bool Transpose = false,
    string Background = ContactSheetOptions.DefaultBackground);

internal sealed record MatrixCell(int Reference, int Condition, int Row, int Column, PixelBox Cell,
    PixelBox Image, int RenderWidth, int RenderHeight, double Scale, int Zoom);

internal sealed record MatrixResult(MatrixSheet Layout, byte[] Png, IReadOnlyList<IReadOnlyList<RenderDiagnostic>> Diagnostics);

internal sealed class MatrixSheet
{
    public const int MaxReferences = 64;
    public const int MaxConditions = 32;
    public const int MaxZoom = 16;
    public const int MaxLabelLength = 256;

    public int Width { get; }
    public int Height { get; }
    public int Rows => Options.Transpose ? Conditions.Length : References.Length;
    public int Columns => Options.Transpose ? References.Length : Conditions.Length;
    public MatrixSheetOptions Options { get; }
    public ImmutableArray<SheetReference> References { get; }
    public ImmutableArray<SheetCondition> Conditions { get; }
    public ImmutableArray<MatrixCell> Cells { get; }

    private MatrixSheet(int width, int height, MatrixSheetOptions options, ImmutableArray<SheetReference> references,
        ImmutableArray<SheetCondition> conditions, ImmutableArray<MatrixCell> cells)
    {
        Width = width;
        Height = height;
        Options = options;
        References = references;
        Conditions = conditions;
        Cells = cells;
    }

    public static MatrixSheet Plan(IReadOnlyList<SheetReference> references, IReadOnlyList<SheetCondition> conditions,
        MatrixSheetOptions options)
    {
        if (references.Count == 0 || conditions.Count == 0)
            throw new DocumentEngineException(EngineErrors.InvalidArguments, "A matrix needs references and conditions");
        if (references.Count > MaxReferences || conditions.Count > MaxConditions)
            throw new DocumentEngineException(EngineErrors.ResourceLimit, "At most 64 references and 32 conditions per matrix");
        var count = references.Count * conditions.Count;
        CheckCells(count);
        if (options.Gap is < 0 or > ContactSheetOptions.MaxGap ||
            options.FitSize is < ContactSheetOptions.MinCellSize or > ContactSheetOptions.MaxCellSize)
            throw new DocumentEngineException(EngineErrors.InvalidProperty, "Invalid gap or fit size");
        options = options with { Background = ReviewColor.ParseOpaque(options.Background) };
        var sources = references.Select(r =>
        {
            if (!double.IsFinite(r.Width) || !double.IsFinite(r.Height) || r.Width <= 0 || r.Height <= 0)
                throw new DocumentEngineException(EngineErrors.InvalidDimensions, "Invalid reference viewport");
            var name = CleanLabel(r.Name, false);
            return r with { Name = name, Label = r.Label is null ? name : CleanLabel(r.Label, true) };
        }).ToImmutableArray();
        var views = conditions.Select(Normalize).ToImmutableArray();
        var widths = new int[options.Transpose ? sources.Length : views.Length];
        var heights = new int[options.Transpose ? views.Length : sources.Length];
        if (options.Labels) Array.Fill(widths, ContactSheetOptions.DefaultCellSize);
        var cells = ImmutableArray.CreateBuilder<MatrixCell>(count);
        for (var i = 0; i < sources.Length; i++)
        {
            var source = sources[i];
            var longer = Math.Max(source.Width, source.Height);
            for (var j = 0; j < views.Length; j++)
            {
                var view = views[j];
                var scale = view.Size == SheetSize.Native ? 1 : (view.Edge ?? options.FitSize) / longer;
                if (scale > RasterExportDimensions.MaxRenderScale)
                    throw new DocumentEngineException(EngineErrors.InvalidDimensions, "Matrix tile scale exceeds 1000");
                if (!RasterExportDimensions.TryMeasure(source.Width, source.Height, scale, out var raster, out var error))
                    throw new DocumentEngineException(EngineErrors.InvalidDimensions, error);
                var (row, column) = options.Transpose ? (j, i) : (i, j);
                var image = new PixelBox(0, 0, raster.Width * view.Zoom, raster.Height * view.Zoom);
                widths[column] = Math.Max(widths[column], image.Width);
                heights[row] = Math.Max(heights[row], image.Height);
                cells.Add(new MatrixCell(i, j, row, column, default, image, raster.Width, raster.Height, scale, view.Zoom));
            }
        }

        // Even before sheet validation, each axis is bounded by 64 slots of at most 8192 × 16 plus spacing.
        var (left, width) = Positions(widths, options.Gap, 0);
        var (top, height) = Positions(heights, options.Gap, options.Labels ? ContactSheetLayout.LabelHeight : 0);
        CheckExtent(width, height);
        for (var k = 0; k < count; k++)
        {
            var item = cells[k];
            var box = new PixelBox(left[item.Column], top[item.Row], widths[item.Column], heights[item.Row]);
            cells[k] = item with
            {
                Cell = box,
                Image = item.Image with
                {
                    X = box.X + (box.Width - item.Image.Width) / 2,
                    Y = box.Y + (box.Height - item.Image.Height) / 2
                }
            };
        }
        return new MatrixSheet(width, height, options, sources, views, cells.MoveToImmutable());
    }

    private static (int[] Starts, int Extent) Positions(int[] lengths, int gap, int band)
    {
        var starts = new int[lengths.Length];
        var next = gap;
        for (var i = 0; i < lengths.Length; i++)
        {
            starts[i] = next;
            next = checked(next + lengths[i] + band + gap);
        }
        return (starts, next);
    }

    internal static void CheckCells(int count)
    {
        if (count > ContactSheetLayout.MaxEntries)
            throw new DocumentEngineException(EngineErrors.ResourceLimit, "At most 256 matrix cells");
    }

    private static void CheckExtent(int width, int height)
    {
        if (width > ContactSheetLayout.MaxDimension || height > ContactSheetLayout.MaxDimension)
            throw new DocumentEngineException(EngineErrors.InvalidDimensions, "Matrix sheet side exceeds 8192 pixels");
        CheckArea((long)width * height);
    }

    internal static void CheckArea(long area)
    {
        if (area > ContactSheetLayout.MaxPixelCount)
            throw new DocumentEngineException(EngineErrors.ResourceLimit, "Matrix sheet exceeds 64000000 pixels");
    }

    private static SheetCondition Normalize(SheetCondition view)
    {
        if (!Enum.IsDefined(view.Size) || view.Zoom is < 1 or > MaxZoom ||
            (view.Size == SheetSize.Edge ? view.Edge is null or < 1 or > 4096 : view.Edge is not null))
            throw new DocumentEngineException(EngineErrors.InvalidProperty, "Expected native, fit or 1–4096 px and zoom 1–16");
        var ground = view.Background is null or "checker" ? view.Background : ReviewColor.ParseOpaque(view.Background);
        var size = view.Size switch
        {
            SheetSize.Native => "native",
            SheetSize.Fit => "fit",
            _ => FormattableString.Invariant($"{view.Edge}px")
        };
        var label = view.Label is null
            ? FormattableString.Invariant($"{size} {ground ?? "source"} {view.Zoom}×")
            : CleanLabel(view.Label, true);
        return view with { Background = ground, Label = label };
    }

    internal static string CleanLabel(string value, bool explicitLabel)
    {
        var text = new StringBuilder();
        var count = 0;
        foreach (var rune in value.EnumerateRunes())
        {
            if (++count > MaxLabelLength)
            {
                if (explicitLabel)
                    throw new DocumentEngineException(EngineErrors.InvalidProperty, "Matrix label exceeds 256 characters");
                break;
            }
            // Rune enumeration replaces unpaired surrogates. Include directional marks and isolates.
            if (Rune.IsControl(rune) || rune.Value is 0x061C or 0x200E or 0x200F or
                >= 0x202A and <= 0x202E or >= 0x2066 and <= 0x206F)
                text.Append(' ');
            else
                text.Append(rune.ToString());
        }
        return text.ToString().Trim();
    }
}
