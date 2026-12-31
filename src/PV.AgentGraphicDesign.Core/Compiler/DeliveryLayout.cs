using PV.AgentGraphicDesign.Core.Language;
using PV.AgentGraphicDesign.Core.Rendering;
using static PV.AgentGraphicDesign.Core.Compiler.DesignCompiler;

namespace PV.AgentGraphicDesign.Core.Compiler;

/// <summary>Compile placement in design units once, before applying output scale.</summary>
internal sealed class DeliveryLayout(IReadOnlyDictionary<string, RgbaImage> images, CancellationToken ct)
{
    internal sealed record Cell(string Input, string Condition, PixelBox Box, PixelBox Image, int Zoom, string Ground);
    private readonly Dictionary<string, (PixelBox Box, double Radius)> _bounds = [];
    private long _work;
    private long _area;

    private void Charge(int width, int height, DrawPlate[] plates)
    {
        var area = (long)width * height;
        if (width is < 1 or > 8192 || height is < 1 or > 8192 || area > 8388608 ||
            (_area += area) > 33554432 || (_work += plates.Sum(p =>
                (long)p.Pixels.Width * p.Pixels.Height + (long)p.Clip.Width * p.Clip.Height)) > 134217728)
            throw new DocumentEngineException(EngineErrors.ResourceLimit, "Delivery exceeds the pixel or sampling budget. Split the recipe.");
    }

    internal RgbaImage Image(string key) => images.TryGetValue(key, out var image) ? image : throw Invalid($"Unknown input {key}.");

    private (PixelBox Box, double Radius) Bounds(string key, RgbaImage image)
    {
        if (_bounds.TryGetValue(key, out var value)) return value;
        int left = image.Width, top = image.Height, right = 0, bottom = 0;
        double squared = 0;
        for (int y = 0; y < image.Height; y++)
        {
            ct.ThrowIfCancellationRequested();
            for (int x = 0; x < image.Width; x++)
            {
                if (image.Alpha(x, y) == 0) continue;
                left = Math.Min(x, left);
                top = Math.Min(y, top);
                right = Math.Max(x + 1, right);
                bottom = Math.Max(y + 1, bottom);
                var dx = x + .5 - image.Width * .5;
                var dy = y + .5 - image.Height * .5;
                squared = Math.Max(squared, dx * dx + dy * dy);
            }
        }
        if (right == 0) throw Invalid($"{key}: cannot fit empty alpha bounds.");
        return _bounds[key] = (new(left, top, right - left, bottom - top), Math.Sqrt(squared));
    }

    internal Presentation Compose(Rendition output, int width)
    {
        var first = output.Layers[0];
        var original = Image(first.Input);
        var natural = first.Trim ? Bounds(first.Input, original).Box : new PixelBox(0, 0, original.Width, original.Height);
        var canvas = output.Canvas ?? [natural.Width, natural.Height];
        if (canvas is not [>= 1 and <= 8192, >= 1 and <= 8192]) throw Invalid("Use canvas [width,height] in 1..8192.");
        int Pixels(int n) => (int)Math.Round((double)(n * width) / canvas[0], MidpointRounding.ToEven);
        int height = Pixels(canvas[1]);
        var layers = new List<DrawPlate>();
        foreach (var layer in output.Layers)
        {
            var image = Image(layer.Input);
            var crop = layer.Trim ? Bounds(layer.Input, image).Box : new PixelBox(0, 0, image.Width, image.Height);
            var rect = layer.Rect ?? [0, 0, canvas[0], canvas[1]];
            var pad = layer.Padding;
            var focus = layer.Focus ?? [.5, .5];
            if (rect.Length != 4 || rect.Any(n => n is < 0 or > 8192) || rect[0] + rect[2] > canvas[0] ||
                rect[1] + rect[3] > canvas[1] || pad is < 0 or > 4096 || Math.Min(rect[2], rect[3]) <= 2 * pad ||
                focus.Length != 2 || focus.Any(v => !double.IsFinite(v) || v is < 0 or > 1))
                throw Invalid("Use an in-canvas rect [x,y,width,height], nonnegative inner padding and focus [0..1,0..1].");
            int x = Pixels(rect[0] + pad), y = Pixels(rect[1] + pad);
            var clip = new PixelBox(x, y, Pixels(rect[0] + rect[2] - pad) - x, Pixels(rect[1] + rect[3] - pad) - y);
            if (clip.Width < 1 || clip.Height < 1) throw Invalid("A layer rounds to an empty rectangle.");
            var sx = (double)clip.Width / crop.Width;
            var sy = (double)clip.Height / crop.Height;
            double factor = layer.Fit switch
            {
                "contain" => Math.Min(sx, sy),
                "cover" => Math.Max(sx, sy),
                "circle" when !layer.Trim && layer.Focus == null && clip.Width == clip.Height && image.Width == image.Height =>
                    clip.Width / (2 * Math.Max(.5, Bounds(layer.Input, image).Radius)),
                _ => throw Invalid("Use contain, cover or circle (centered square source and target, no trim or focus).")
            };
            double w = crop.Width * factor, h = crop.Height * factor;
            if (layer.Fit == "circle") w = h = Math.Floor(w / 2) * 2;
            if (Math.Min(w, h) < .5 || Math.Max(w, h) > 65536)
                throw new DocumentEngineException(EngineErrors.ResourceLimit, "Layer scale outside presentation limits.");
            layers.Add(new(image, crop, clip, x + (clip.Width - w) * focus[0], y + (clip.Height - h) * focus[1], w, h));
        }
        var plates = layers.ToArray();
        Charge(width, height, plates);
        return new(width, height, output.Background == null ? null : ReviewColor.ParseOpaque(output.Background), plates, []);
    }

    internal (Presentation Plan, List<Cell> Cells) Matrix(Board board)
    {
        if (board.Rows.Length is < 1 or > 32 || board.Columns.Length is < 1 or > 16 ||
            board.Rows.Length * board.Columns.Length > 128 || board.Rows.Any(r => r == null) ||
            board.Rows.Distinct().Count() != board.Rows.Length || board.Columns.Any(c => c == null ||
                !JsonSyntax.Key().IsMatch(c.Key) || c.Size is < 1 or > 2048 || c.Zoom is < 1 or > 16 || c.Size * c.Zoom > 4096) ||
            board.Columns.Select(c => c.Key).Distinct().Count() != board.Columns.Length)
            throw Invalid("Expected distinct rows and named columns, size 1..2048, zoom 1..16, up to 128 cells.");
        int rowHeight = board.Columns.Max(c => c.Size * c.Zoom) + 32;
        int width = board.Columns.Sum(c => Math.Max(96, c.Size * c.Zoom) + 8) + 8;
        int height = board.Rows.Length * rowHeight + 8;
        var cells = new List<Cell>();
        var plates = new List<DrawPlate>();
        var captions = new List<Caption>();
        int y = 8;
        foreach (var row in board.Rows)
        {
            var image = Image(row);
            int x = 8;
            foreach (var column in board.Columns)
            {
                int side = column.Size * column.Zoom;
                int span = Math.Max(96, side);
                var cell = new PixelBox(x + (span - side) / 2, y + (rowHeight - 32 - side) / 2, side, side);
                var fit = ContactSheetLayout.Fit(image.Width, image.Height, new(0, 0, column.Size, column.Size));
                var box = new PixelBox(cell.X + fit.X * column.Zoom, cell.Y + fit.Y * column.Zoom,
                    fit.Width * column.Zoom, fit.Height * column.Zoom);
                var ground = column.Background == "checker" ? "checker" : ReviewColor.ParseOpaque(column.Background);
                cells.Add(new(row, column.Key, cell, box, column.Zoom, ground));
                plates.Add(new(image, new(0, 0, image.Width, image.Height), cell, box.X, box.Y, box.Width, box.Height, ground, column.Zoom));
                captions.Add(new($"{row} / {column.Key}", new(x, y + rowHeight - 32, span, 24)));
                x += span + 8;
            }
            y += rowHeight;
        }
        var draws = plates.ToArray();
        Charge(width, height, draws);
        return (new(width, height, "#f4f4f5", draws, [.. captions]), cells);
    }
}
