using PV.AgentGraphicDesign.Core.Assets;
using PV.AgentGraphicDesign.Core.Language;
using PV.AgentGraphicDesign.Core.Rendering;
using static PV.AgentGraphicDesign.Core.Compiler.DesignCompiler;

namespace PV.AgentGraphicDesign.Core.Compiler;

/// <summary>Collect viewing-size evidence from decoded frames without changing native loss checks.</summary>
internal sealed class FilmStrip
{
    private readonly Film _film;
    private readonly FilmView _view;
    private readonly int _height;
    private readonly List<DrawPlate> _plates = [];
    private readonly List<object> _rows = [];

    internal FilmStrip(FilmPlan plan, FilmView view)
    {
        _film = plan.Source;
        _view = view;
        if (view.Samples.Length > 8) throw AssetManifest.Limit("view samples", 8);
        if (view.Regions?.Count > 8) throw AssetManifest.Limit("view regions", 8);
        if (view.Width < 1 || view.Width > _film.Width || view.Samples.Length == 0 ||
            view.Samples.Any(i => i < plan.Frames[0].Frame || i > plan.Frames[^1].Frame) ||
            !view.Samples.SequenceEqual(view.Samples.Distinct().Order()))
            throw Invalid("Use a positive view width up to canvas width and 1..8 increasing absolute samples within the assessment.");
        _height = Math.Max(1, (_film.Height * view.Width + _film.Width / 2) / _film.Width);
        if (view.Width > 640 || _height > 640) throw AssetManifest.Limit("view side", 640);
        foreach (var (name, box) in view.Regions ?? [])
            if (!JsonSyntax.Key().IsMatch(name) || box == null || box.X < 0 || box.Y < 0 ||
                box.Width < 1 || box.Height < 1 || box.X > _film.Width - box.Width || box.Y > _film.Height - box.Height)
                throw Invalid("Give each view region a simple name and a positive rectangle inside the film canvas.");
    }

    internal void Sample(FilmFrame frame, RgbaImage decoded, Action<string> flag, CancellationToken ct)
    {
        if (!_view.Samples.Contains(frame.Frame)) return;
        int width = _view.Width, top = _plates.Count * _height;
        var image = Reduce(decoded, width, _height, ct);
        _plates.Add(new(image, new(0, 0, width, _height), new(0, top, width, _height), 0, top, width, _height));
        var regions = new List<object>();
        foreach (var (key, box) in (_view.Regions ?? []).OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            int x = box.X * width / _film.Width, y = box.Y * _height / _film.Height;
            int right = ((box.X + box.Width) * width + _film.Width - 1) / _film.Width;
            int bottom = ((box.Y + box.Height) * _height + _film.Height - 1) / _film.Height;
            var projection = new MatrixRegion(x, y, right - x, bottom - y);
            int spread = Spread(image, projection, ct);
            bool low = spread < 32;
            if (low) flag("lowRegionContrast");
            regions.Add(new { key, source = box, projection, lumaSpread = spread, low });
        }
        var titles = new List<object>();
        foreach (var layer in _film.Overlays ?? [])
        {
            if (layer.Graphic is not { Kind: "title" } title ||
                frame.Frame < layer.Start || frame.Frame >= layer.Start + layer.Length) continue;
            double sizePx = (double)title.Size * _height / _film.Height;
            double charactersPerSecond = (double)title.Text!.Length * _film.Fps / layer.Length;
            bool small = sizePx < 12, fast = charactersPerSecond > 16;
            if (small) flag("smallViewTitle");
            if (fast) flag("fastViewTitle");
            titles.Add(new { layer.Key, layer.Use, frame.Position(layer).Opacity, sizePx, charactersPerSecond, small, fast });
        }
        _rows.Add(new { frame.Frame, top, regions, titles });
    }

    internal object Finish(IPresentationRenderer backend, Dictionary<string, byte[]> files, CancellationToken ct)
    {
        const string file = "view.png";
        var strip = backend.Encode(new(_view.Width, _height * _plates.Count, "#000000", [.. _plates], []), "png", 100, ct);
        files.Add(file, strip);
        return new
        {
            file,
            sha256 = Hash(strip),
            _view.Width,
            rowHeight = _height,
            rows = _rows,
            scope = "Advisory: regional luma spread and scheduled title estimates. Inspect actual visibility and readability."
        };
    }

    // Measure overlap in integer units of 1/width and 1/height source pixels.
    // Each output box has area source.Width * source.Height, including fractional edge pixels.
    private static RgbaImage Reduce(RgbaImage source, int width, int height, CancellationToken ct)
    {
        var input = source.Pixels.Span;
        var output = new byte[width * height * 4];
        int area = source.Width * source.Height;
        for (int y = 0; y < height; y++)
        {
            ct.ThrowIfCancellationRequested();
            int top = y * source.Height, bottom = top + source.Height;
            for (int x = 0; x < width; x++)
            {
                int left = x * source.Width, right = left + source.Width;
                int r = 0, g = 0, b = 0;
                for (int sy = top / height; sy * height < bottom; sy++)
                {
                    if ((sy & 63) == 0) ct.ThrowIfCancellationRequested();
                    int dy = Math.Min(bottom, (sy + 1) * height) - Math.Max(top, sy * height);
                    for (int sx = left / width; sx * width < right; sx++)
                    {
                        int weight = dy * (Math.Min(right, (sx + 1) * width) - Math.Max(left, sx * width));
                        int i = (sy * source.Width + sx) * 4;
                        r += input[i] * weight;
                        g += input[i + 1] * weight;
                        b += input[i + 2] * weight;
                    }
                }
                int p = (y * width + x) * 4;
                output[p] = (byte)((r + area / 2) / area);
                output[p + 1] = (byte)((g + area / 2) / area);
                output[p + 2] = (byte)((b + area / 2) / area);
                output[p + 3] = 255;
            }
        }
        return new(width, height, output);
    }

    private static int Spread(RgbaImage image, MatrixRegion box, CancellationToken ct)
    {
        var histogram = new int[256];
        var pixels = image.Pixels.Span;
        for (int y = box.Y; y < box.Y + box.Height; y++)
        {
            ct.ThrowIfCancellationRequested();
            for (int x = box.X; x < box.X + box.Width; x++)
            {
                int i = (y * image.Width + x) * 4;
                histogram[(54 * pixels[i] + 183 * pixels[i + 1] + 19 * pixels[i + 2]) / 256]++;
            }
        }
        int Rank(int index)
        {
            int value = 0;
            while (index >= histogram[value]) index -= histogram[value++];
            return value;
        }
        int count = box.Width * box.Height, trim = count / 20;
        return Rank(count - 1 - trim) - Rank(trim);
    }
}
