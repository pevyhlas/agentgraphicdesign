using PV.AgentGraphicDesign.Core.Lint;

namespace PV.AgentGraphicDesign.Core.Rendering;

/// <summary>Descriptive measurements on one delivered raster, without inferred feature identities.</summary>
internal static class RasterLegibility
{
    internal sealed record Contrast(string Background, int? BelowThree, double? MinimumRatio);
    internal sealed record Measures(int ForegroundPixels, int TotalPixels, int Islands, int Holes,
        int? SinglePixelRuns, int? SinglePixelGaps, Contrast[] Grounds, string? Unavailable);

    internal static Measures Measure(RgbaImage image, string[] grounds, CancellationToken ct,
        Action<int>? belowThreshold = null)
    {
        int width = image.Width, height = image.Height, area = width * height;
        if (area > 4194304 || grounds.Length is < 1 or > 4)
            throw new DocumentEngineException(EngineErrors.ResourceLimit, "Raster analysis exceeds its pixel or ground budget.");
        ct.ThrowIfCancellationRequested();
        var mask = new byte[area];
        int foreground = 0;
        var pixels = image.Pixels.Span;
        for (int i = 0; i < area; i++)
        {
            if ((i & 8191) == 0) ct.ThrowIfCancellationRequested();
            if (pixels[4 * i + 3] < 128) continue;
            mask[i] = 1;
            foreground++;
        }
        string? unavailable = foreground == 0 ? "empty-mask" : foreground == area ? "full-mask" : null;
        Contrast OnGround(string ground)
        {
            if (unavailable != null) return new(ground, null, null);
            if (!SrgbColor.TryParse(ground, out var paper))
                throw new DocumentEngineException(EngineErrors.InvalidProperty, "Invalid analysis ground.");
            int low = 0;
            double min = 21;
            for (int y = 0; y < height; y++)
            {
                ct.ThrowIfCancellationRequested();
                for (int x = 0; x < width; x++)
                {
                    if (mask[y * width + x] == 0) continue;
                    var p = image.Pixel(x, y);
                    var ratio = WcagContrast.Ratio(new SrgbColor(p.R / 255d, p.G / 255d, p.B / 255d, p.A / 255d), paper);
                    if (ratio < 3)
                    {
                        low++;
                        belowThreshold?.Invoke(y * width + x);
                    }
                    min = Math.Min(min, ratio);
                }
            }
            return new(ground, low, Math.Round(min, 6));
        }
        var contrast = grounds.Select(OnGround).ToArray();
        if (unavailable != null)
            return new(foreground, area, foreground == 0 ? 0 : 1, 0, null, null, contrast, unavailable);

        int thin = 0, gaps = 0;
        void Scan(int start, int count, int stride)
        {
            ct.ThrowIfCancellationRequested();
            for (int i = 0, p = start; i < count; i++, p += stride)
            {
                bool before = i > 0 && mask[p - stride] == 1;
                bool after = i + 1 < count && mask[p + stride] == 1;
                if (mask[p] == 1 && !before && !after) thin++;
                if (mask[p] == 0 && before && after) gaps++;
            }
        }
        for (int y = 0; y < height; y++) Scan(y * width, width, 1);
        for (int x = 0; x < width; x++) Scan(x, height, width);

        // Mark on enqueue. The same queue covers all components, even a checkerboard.
        var queue = new int[area];
        int islands = 0, holes = 0;
        for (int start = 0; start < area; start++)
        {
            if ((start & 8191) == 0) ct.ThrowIfCancellationRequested();
            byte value = mask[start];
            if (value == 2) continue;
            int end = 0;
            void Visit(int index)
            {
                if (mask[index] != value) return;
                mask[index] = 2;
                queue[end++] = index;
            }
            Visit(start);
            bool edge = false;
            for (int i = 0; i < end; i++)
            {
                if ((i & 8191) == 0) ct.ThrowIfCancellationRequested();
                int p = queue[i], x = p % width, y = p / width;
                edge |= x == 0 || x == width - 1 || y == 0 || y == height - 1;
                if (x > 0) Visit(p - 1);
                if (x < width - 1) Visit(p + 1);
                if (y > 0) Visit(p - width);
                if (y < height - 1) Visit(p + width);
                if (value == 0) continue;
                if (x > 0 && y > 0) Visit(p - width - 1);
                if (x < width - 1 && y > 0) Visit(p - width + 1);
                if (x > 0 && y < height - 1) Visit(p + width - 1);
                if (x < width - 1 && y < height - 1) Visit(p + width + 1);
            }
            if (value == 1) islands++;
            else if (!edge) holes++;
        }
        return new(foreground, area, islands, holes, thin, gaps, contrast, null);
    }
}
