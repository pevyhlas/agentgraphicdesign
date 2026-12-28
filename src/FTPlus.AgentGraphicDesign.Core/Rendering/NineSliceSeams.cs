using FTPlus.AgentGraphicDesign.Core.Authoring;

namespace FTPlus.AgentGraphicDesign.Core.Rendering;

/// <summary>Offset is the row for a vertical seam or column for a horizontal seam.</summary>
public sealed record SeamMeasurement(string Seam, int Samples, int Mismatches, int MaxDelta, int WorstOffset);

public sealed record NineSliceSeamReport(byte Tolerance, IReadOnlyList<SeamMeasurement> Seams)
{
    public bool Passed => Seams.Count > 0 && Seams.All(seam => seam.Mismatches == 0);
}

/// <summary>Checks adjacent texels across slice cuts and, optionally, across repeating center bands.</summary>
public static class NineSliceSeams
{
    public static NineSliceSeamReport Validate(LinkedPng source, NineSlice slice,
        NineSliceMode mode = NineSliceMode.Stretch, byte tolerance = 0)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (mode is not (NineSliceMode.Stretch or NineSliceMode.Tile))
            throw new ArgumentOutOfRangeException(nameof(mode));
        var repeat = mode == NineSliceMode.Tile;
        return Validate(source.Rgba, source.Width, source.Height, slice, tolerance, repeat, repeat);
    }

    public static NineSliceSeamReport Validate(RgbaImage image, int left, int top, int right, int bottom,
        byte tolerance = 0, bool repeatX = false, bool repeatY = false)
    {
        ArgumentNullException.ThrowIfNull(image);
        return Validate(image.Pixels.Span, image.Width, image.Height, new NineSlice(left, top, right, bottom),
            tolerance, repeatX, repeatY);
    }

    private static NineSliceSeamReport Validate(ReadOnlySpan<byte> pixels, int width, int height,
        NineSlice slice, byte tolerance, bool repeatX, bool repeatY)
    {
        var (left, top, right, bottom) = slice;
        if (left < 0 || right < 0 || (long)left + right >= width ||
            top < 0 || bottom < 0 || (long)top + bottom >= height)
            throw new ArgumentException("Nonnegative borders must leave a nonempty center", nameof(slice));

        var endX = width - right;
        var endY = height - bottom;
        var seams = new List<SeamMeasurement>();
        if (left > 0)
            Measure(pixels, "left", true, left - 1, left);
        if (right > 0)
            Measure(pixels, "right", true, endX - 1, endX);
        if (top > 0)
            Measure(pixels, "top", false, top - 1, top);
        if (bottom > 0)
            Measure(pixels, "bottom", false, endY - 1, endY);
        if (repeatX)
            Measure(pixels, "repeatX", true, endX - 1, left);
        if (repeatY)
            Measure(pixels, "repeatY", false, endY - 1, top);
        return new NineSliceSeamReport(tolerance, seams);

        void Measure(ReadOnlySpan<byte> data, string name, bool vertical, int first, int second)
        {
            var samples = vertical ? height : width;
            var mismatches = 0;
            var maximum = 0;
            var offset = 0;
            for (var i = 0; i < samples; i++)
            {
                var a = Pixel(data, vertical ? i * width + first : first * width + i);
                var b = Pixel(data, vertical ? i * width + second : second * width + i);
                var delta = Difference(a, b);
                if (delta > tolerance)
                    mismatches++;
                if (delta > maximum)
                {
                    maximum = delta;
                    offset = i;
                }
            }
            seams.Add(new SeamMeasurement(name, samples, mismatches, maximum, offset));
        }
    }

    private static RgbaPixel Pixel(ReadOnlySpan<byte> data, int index)
    {
        var pixel = data.Slice(index * 4, 4);
        return new RgbaPixel(pixel[0], pixel[1], pixel[2], pixel[3]);
    }

    private static int Difference(RgbaPixel a, RgbaPixel b)
    {
        // Premultiply before comparing: RGB carries no visible information at alpha zero.
        int Channel(byte x, byte y) => (Math.Abs(x * a.A - y * b.A) + 127) / 255;
        return Math.Max(Math.Max(Channel(a.R, b.R), Channel(a.G, b.G)),
            Math.Max(Channel(a.B, b.B), Math.Abs(a.A - b.A)));
    }
}
