using PV.AgentGraphicDesign.Core.Pixels;
using static PV.AgentGraphicDesign.Core.Compiler.DesignCompiler;

namespace PV.AgentGraphicDesign.Core.Motion;

internal sealed record Paint(string Key, string Shape, int[] Rect, string Color, decimal Opacity = 1,
    string Filter = "none", int[]? Selection = null, int[][]? Points = null, bool Visible = true);
internal sealed record Placement(string Key, int[] Offset);
internal sealed record Adjustment(string Key, int[] Rect, string Filter, bool Visible = true);
internal sealed record Illustration(int Version, string Key, int Width, int Height, Paint[] Layers,
    Placement? Base = null, Adjustment[]? Adjustments = null);

/// <summary>Procedural layers rasterize into the same linear fixed-point evaluator as native stills.</summary>
internal static class PaintEngine
{
    internal const long PixelBudget = 32_000_000;

    private static void Charge(ref long remaining, long pixels)
    {
        if ((remaining -= pixels) < 0)
            throw new DocumentEngineException(EngineErrors.ResourceLimit,
                $"Motion pixel budget exceeded (maximum {PixelBudget}). Reduce dimensions, paint or adjustments.");
    }

    internal static void Key(string key)
    {
        if (key.Length is < 1 or > 64 || !char.IsAsciiLetterLower(key[0]) ||
            key.Any(c => !char.IsAsciiLetterLower(c) && !char.IsAsciiDigit(c) && c is not ('_' or '-')))
            throw Invalid("Use 1..64 lowercase identifiers beginning with a letter.");
    }

    internal static void Check(Illustration art, ref long budget, HashSet<string>? definitions = null)
    {
        Key(art.Key);
        int layers = art.Layers.Length + (art.Base == null ? 0 : 1);
        if (art.Version != 1 || art.Width is < 1 or > 1024 || art.Height is < 1 or > 1024 ||
            layers is < 1 or > 16)
            throw Invalid("Expected artwork v1, 1..1024 px and 1..16 layers including any base.");
        if (art.Base is { } placement)
        {
            if (definitions?.Contains(placement.Key) != true || placement.Offset.Length != 2 ||
                placement.Offset.Any(n => n is < -2048 or > 2048))
                throw Invalid("Only cels may place a defined illustration with an integer XY offset in ±2048.");
            Charge(ref budget, art.Width * art.Height);
        }
        static bool Box(int[] r) => r.Length == 4 && r[0] is >= -2048 and <= 2048 &&
            r[1] is >= -2048 and <= 2048 && r[2] is >= 1 and <= 2048 && r[3] is >= 1 and <= 2048;
        var keys = new HashSet<string>();
        foreach (var layer in art.Layers)
        {
            if (layer == null) throw Invalid("Missing layer.");
            Key(layer.Key);
            if (!keys.Add(layer.Key) || !Box(layer.Rect) || layer.Selection != null && !Box(layer.Selection) ||
                layer.Filter is not ("none" or "invert" or "grayscale") ||
                layer.Opacity is < 0 or > 1 || layer.Opacity != decimal.Round(layer.Opacity, 6) ||
                layer.Color.Length != 9 || layer.Color[0] != '#' || !layer.Color.Skip(1).All(char.IsAsciiHexDigit) ||
                layer.Shape is not ("rect" or "ellipse" or "diamond" or "brush") ||
                (layer.Shape == "brush") != (layer.Points != null) ||
                layer.Points != null && (layer.Points.Length is < 1 or > 256 ||
                    layer.Points.Any(p => p is not { Length: 2 } || p.Any(n => n is < -2048 or > 2048))))
                throw Invalid($"Invalid shape, selection, brush, color or filter on {layer.Key}.");
            Charge(ref budget, (long)art.Width * art.Height + (long)layer.Rect[2] * layer.Rect[3] * (layer.Points?.Length ?? 1));
        }
        if (art.Adjustments?.Length > 16) throw Invalid("Expected at most 16 adjustments.");
        keys.Clear();
        foreach (var step in art.Adjustments ?? [])
        {
            if (step == null || !keys.Add(step.Key) || !Box(step.Rect) || step.Filter is not ("invert" or "grayscale"))
                throw Invalid("Expected unique adjustments with a rectangle and invert or grayscale.");
            Key(step.Key);
            Charge(ref budget, art.Width * art.Height);
        }
    }

    private static void Filter(Span<byte> color, string filter)
    {
        if (filter == "invert")
            for (int i = 0; i < 3; i++) color[i] = (byte)(255 - color[i]);
        if (filter == "grayscale")
            color[0] = color[1] = color[2] = (byte)((54 * color[0] + 183 * color[1] + 19 * color[2] + 128) / 256);
    }

    private static byte[] Rasterize(Paint paint, int width, int height, CancellationToken ct)
    {
        byte[] pixels = new byte[checked(width * height * 4)];
        var color = Convert.FromHexString(paint.Color[1..]);
        Filter(color, paint.Filter);
        var r = paint.Rect;
        var selection = paint.Selection ?? [0, 0, width, height];
        long w = r[2], h = r[3];
        foreach (var offset in paint.Points ?? [[0, 0]])
        {
            int left = r[0] + offset[0], top = r[1] + offset[1];
            int x0 = Math.Max(0, Math.Max(left, selection[0])), y0 = Math.Max(0, Math.Max(top, selection[1]));
            int x1 = Math.Min(width, Math.Min(left + r[2], selection[0] + selection[2]));
            int y1 = Math.Min(height, Math.Min(top + r[3], selection[1] + selection[3]));
            for (int y = y0; y < y1; y++)
            {
                ct.ThrowIfCancellationRequested();
                for (int x = x0; x < x1; x++)
                {
                    long dx = Math.Abs(2 * (x - left) + 1 - w) * h;
                    long dy = Math.Abs(2 * (y - top) + 1 - h) * w;
                    if (paint.Shape == "diamond" ? dx + dy > w * h :
                        paint.Shape != "rect" && dx * dx + dy * dy > w * w * h * h) continue;
                    color.CopyTo(pixels, 4 * (y * width + x));
                }
            }
        }
        return pixels;
    }

    private static (NativePixelDocument Document, Dictionary<string, byte[]> Payloads) Stack(
        int width, int height, IEnumerable<(byte[] Pixels, decimal Opacity)> layers)
    {
        Dictionary<string, byte[]> buffers = [];
        List<PixelLayerInfo> items = [];
        foreach (var (pixels, opacity) in layers)
        {
            var digest = Hash(pixels);
            // This in-memory view has the native payload's header offset. It is never persisted.
            if (!buffers.ContainsKey(digest))
            {
                var framed = new byte[24 + pixels.Length];
                pixels.CopyTo(framed, 24);
                buffers.Add(digest, framed);
            }
            items.Add(new(new Guid(items.Count + 1, 0, 0, new byte[8]), digest, true, opacity, digest, null));
        }
        return (new(Guid.Empty, 1, "composite", width, height, [.. items]), buffers);
    }

    private static byte[] Place(Illustration art, Illustration source, byte[] rgba, CancellationToken ct)
    {
        var result = new byte[art.Width * art.Height * 4];
        int dx = art.Base!.Offset[0], dy = art.Base.Offset[1];
        int left = Math.Max(0, dx), right = Math.Min(art.Width, dx + source.Width);
        if (right <= left) return result;
        for (int y = Math.Max(0, dy); y < Math.Min(art.Height, dy + source.Height); y++)
        {
            ct.ThrowIfCancellationRequested();
            rgba.AsSpan(4 * ((y - dy) * source.Width + left - dx), 4 * (right - left))
                .CopyTo(result.AsSpan(4 * (y * art.Width + left)));
        }
        return result;
    }

    internal static byte[] Draw(Illustration art, CancellationToken ct,
        Func<string, (Illustration Source, byte[] Pixels)>? resolve = null)
    {
        IEnumerable<(byte[], decimal)> Layers()
        {
            if (art.Base != null)
            {
                var (source, pixels) = resolve!(art.Base.Key);
                yield return (Place(art, source, pixels, ct), 1m);
            }
            foreach (var layer in art.Layers)
                yield return (Rasterize(layer, art.Width, art.Height, ct), layer.Visible ? layer.Opacity : 0);
        }
        ct.ThrowIfCancellationRequested();
        var stack = Stack(art.Width, art.Height, Layers());
        var rgba = NativePixelRenderer.CompositeRgba(stack.Document, stack.Payloads, ct.ThrowIfCancellationRequested);
        foreach (var step in art.Adjustments ?? [])
        {
            if (!step.Visible) continue;
            var r = step.Rect;
            for (int y = Math.Max(0, r[1]); y < Math.Min(art.Height, r[1] + r[3]); y++)
            {
                ct.ThrowIfCancellationRequested();
                for (int x = Math.Max(0, r[0]); x < Math.Min(art.Width, r[0] + r[2]); x++)
                {
                    var pixel = rgba.AsSpan((y * art.Width + x) * 4, 4);
                    if (pixel[3] != 0) Filter(pixel, step.Filter);
                }
            }
        }
        return rgba;
    }

    internal static byte[] Png(int width, int height, byte[] rgba, CancellationToken ct, byte[]? previous = null)
    {
        var stack = Stack(width, height, previous == null ? [(rgba, 1m)] : [(previous, .3m), (rgba, 1m)]);
        return NativePixelRenderer.Encode(stack.Document, stack.Payloads, new(0, 0, width, height),
            width * height * 5 + 32768, ct.ThrowIfCancellationRequested).Data;
    }
}
