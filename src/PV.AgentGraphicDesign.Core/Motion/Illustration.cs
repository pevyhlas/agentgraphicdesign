using PV.AgentGraphicDesign.Core.Pixels;
using static PV.AgentGraphicDesign.Core.Compiler.DesignCompiler;

namespace PV.AgentGraphicDesign.Core.Motion;

internal sealed record Paint(string Key, string Shape, int[] Rect, string Color, decimal Opacity = 1,
    string Filter = "none", int[]? Selection = null, int[][]? Points = null, bool Visible = true);
internal sealed record Illustration(int Version, string Key, int Width, int Height, Paint[] Layers);

/// <summary>Procedural layers rasterize into the same linear fixed-point evaluator as native stills.</summary>
internal static class PaintEngine
{
    internal static void Key(string key)
    {
        if (key.Length is < 1 or > 64 || !char.IsAsciiLetterLower(key[0]) ||
            key.Any(c => !char.IsAsciiLetterLower(c) && !char.IsAsciiDigit(c) && c is not ('_' or '-')))
            throw Invalid("Use 1..64 lowercase identifiers beginning with a letter.");
    }

    internal static void Check(Illustration art, ref long budget)
    {
        Key(art.Key);
        if (art.Version != 1 || art.Width is < 1 or > 1024 || art.Height is < 1 or > 1024 ||
            art.Layers.Length is < 1 or > 16)
            throw Invalid("Expected artwork v1, 1..1024 px and 1..16 layers.");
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
            budget -= (long)art.Width * art.Height + (long)layer.Rect[2] * layer.Rect[3] * (layer.Points?.Length ?? 1);
            if (budget < 0) throw Invalid("Layer and stamp pixel budget exceeded.");
        }
    }

    private static byte[] Rasterize(Paint paint, int width, int height, CancellationToken ct)
    {
        byte[] pixels = new byte[checked(width * height * 4)];
        var color = Convert.FromHexString(paint.Color[1..]);
        if (paint.Filter == "invert")
            for (int i = 0; i < 3; i++) color[i] = (byte)(255 - color[i]);
        if (paint.Filter == "grayscale")
            color[0] = color[1] = color[2] = (byte)((54 * color[0] + 183 * color[1] + 19 * color[2] + 128) / 256);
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

    internal static byte[] Draw(Illustration art, CancellationToken ct)
    {
        var stack = Stack(art.Width, art.Height, art.Layers.Select(layer =>
            (Rasterize(layer, art.Width, art.Height, ct), layer.Visible ? layer.Opacity : 0)));
        return NativePixelRenderer.CompositeRgba(stack.Document, stack.Payloads, ct.ThrowIfCancellationRequested);
    }

    internal static byte[] Png(int width, int height, byte[] rgba, CancellationToken ct, byte[]? previous = null)
    {
        var stack = Stack(width, height, previous == null ? [(rgba, 1m)] : [(previous, .3m), (rgba, 1m)]);
        return NativePixelRenderer.Encode(stack.Document, stack.Payloads, new(0, 0, width, height),
            width * height * 5 + 32768, ct.ThrowIfCancellationRequested).Data;
    }
}
