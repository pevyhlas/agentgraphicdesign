namespace PV.AgentGraphicDesign.Core.Rendering;

internal sealed record RegionMeasure(Guid Id, double Coverage, double Fraction, string? ColourBasis, bool GroundChecked);
internal sealed record GroundMeasure(Guid Id, string Background, string Colour, double Ratio);
internal sealed record PairMeasure(Guid First, Guid Second, string Background, double Ratio);
internal sealed record LegibilityFinding(string Code, Guid? First = null, Guid? Second = null, string? Background = null);
internal sealed record LegibilitySamples(RegionMeasure[] Regions, List<GroundMeasure> Grounds, List<PairMeasure> Pairs,
    int? OutsideSafeZone, List<LegibilityFinding> Findings)
{
    internal bool Unsupported => Regions.Length == 0 || Regions.Any(r => r.ColourBasis is null);

    // Work in paint order. Saturated owners take priority over any later, faint fringe.
    internal static LegibilitySamples Measure(RgbaImage artwork, RgbaImage[] masks, RgbaImage? residual,
        Guid[] ids, LegibilitySettings settings, CancellationToken ct)
    {
        var width = artwork.Width;
        var height = artwork.Height;
        var area = width * height;
        var count = ids.Length;
        var peak = new byte[count];
        var owners = new byte[area]; // one-based, zero means unowned
        var touched = new byte[area];
        for (var k = 0; k < count; k++)
        {
            var pixels = masks[k].Pixels.Span;
            for (var i = 0; i < area; i++)
            {
                if ((i & 4095) == 0) ct.ThrowIfCancellationRequested();
                var alpha = pixels[i * 4 + 3];
                if (alpha == 0) continue;
                peak[k] = Math.Max(peak[k], alpha);
                touched[i]++;
                if (alpha >= 128 || owners[i] == 0 || masks[owners[i] - 1].Pixels.Span[i * 4 + 3] < 128)
                    owners[i] = (byte)(k + 1);
            }
        }

        var adjacent = new bool[count, count];
        var coverage = new long[count];
        var exclusive = new Mean[count];
        var overlap = new Mean[count];
        var outside = 0;
        for (var y = 0; y < height; y++)
        {
            ct.ThrowIfCancellationRequested();
            for (var x = 0; x < width; x++)
            {
                var i = y * width + x;
                var actual = artwork.Pixel(x, y);
                if (settings.SafeZone && actual.A >= 128 && Outside(x, y, width))
                    outside++;
                var owner = owners[i] - 1;
                if (owner < 0) continue;
                if (x != 0) Connect(owner, owners[i - 1] - 1);
                if (y != 0) Connect(owner, owners[i - width] - 1);
                var pixel = masks[owner].Pixel(x, y);
                coverage[owner] += pixel.A;
                if (4 * pixel.A < 3 * peak[owner]) continue;
                if (touched[i] == 1 && (residual is null || residual.Alpha(x, y) == 0))
                    exclusive[owner].Add(pixel);
                overlap[owner].Add(actual);
            }
        }

        var regions = new RegionMeasure[count];
        var samples = new LegibilitySamples(regions, [], [], settings.SafeZone ? outside : null, []);
        for (var i = 0; i < count; i++)
        {
            var basis = exclusive[i].Count != 0 ? "exclusive" : overlap[i].Peak != 0 ? "overlap" : null;
            regions[i] = new(ids[i], Round(coverage[i] / 255d), Round(coverage[i] / (255d * area)), basis, basis == "exclusive");
        }
        foreach (var ground in settings.Backgrounds)
        {
            ct.ThrowIfCancellationRequested();
            var rgb = Convert.FromHexString(ground.AsSpan(1));
            var background = LegibilityContrast.Luminance(rgb[0], rgb[1], rgb[2]);
            var luminance = new double[count];
            for (var i = 0; i < count; i++)
            {
                if (regions[i].ColourBasis is null) continue;
                var colour = regions[i].GroundChecked
                    ? exclusive[i].Composite(peak[i], rgb)
                    : overlap[i].Composite(overlap[i].Peak, rgb);
                luminance[i] = LegibilityContrast.Luminance(colour.R, colour.G, colour.B);
                var ratio = LegibilityContrast.Ratio(luminance[i], background);
                samples.Grounds.Add(new(ids[i], ground, $"#{colour.R:x2}{colour.G:x2}{colour.B:x2}", Round(ratio)));
                if (regions[i].GroundChecked && ratio < settings.MinContrast)
                    samples.Findings.Add(new("LEGIBILITY_LOW_CONTRAST", ids[i], null, ground));
            }
            for (var i = 0; i < count; i++)
                for (var j = i + 1; j < count; j++)
                {
                    if (!adjacent[i, j] || regions[i].ColourBasis is null || regions[j].ColourBasis is null)
                        continue;
                    var ratio = LegibilityContrast.Ratio(luminance[i], luminance[j]);
                    samples.Pairs.Add(new(ids[i], ids[j], ground, Round(ratio)));
                    if (settings.MinPairContrast is double threshold && ratio < threshold)
                        samples.Findings.Add(new("LEGIBILITY_LOW_CONTRAST", ids[i], ids[j], ground));
                }
        }
        if (outside != 0) samples.Findings.Add(new("ASSET_SAFE_ZONE"));
        return samples;

        void Connect(int first, int second)
        {
            if (second >= 0 && second != first)
                adjacent[Math.Min(first, second), Math.Max(first, second)] = true;
        }
    }

    // Squared distance in doubled pixel-centre coordinates, radius 2 * 0.4 * width.
    private static bool Outside(int x, int y, int width)
    {
        long dx = 2 * x + 1 - width, dy = 2 * y + 1 - width;
        return 25 * (dx * dx + dy * dy) > 16L * width * width;
    }

    private static double Round(double value) => Math.Round(value, 6, MidpointRounding.AwayFromZero);

    private struct Mean
    {
        private long _red, _green, _blue;
        internal int Count;
        internal byte Peak;

        internal void Add(RgbaPixel pixel)
        {
            Count++;
            Peak = Math.Max(Peak, pixel.A);
            _red += pixel.R;
            _green += pixel.G;
            _blue += pixel.B;
        }

        internal readonly RgbaPixel Composite(byte alpha, byte[] ground)
        {
            var count = (long)Count;
            byte Channel(long sum, int background) =>
                (byte)((sum * alpha + background * (255 - alpha) * count + 255 * count / 2) / (255 * count));
            return new(Channel(_red, ground[0]), Channel(_green, ground[1]), Channel(_blue, ground[2]), 255);
        }
    }
}
