using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;
using PV.AgentGraphicDesign.Core.Artifacts;
using PV.AgentGraphicDesign.Core.Pixels;
using PV.AgentGraphicDesign.Core.Rendering;

namespace PV.AgentGraphicDesign.Core.Authoring;

public sealed record RegionReview(PixelRect Region, int ChangedPixels, int MaxChannelDelta,
    string ExpectedRgbaSha256, string ActualRgbaSha256);

public sealed record SheetCell(PixelRect Region, RgbaImage Image, int BorderViolations, int VisiblePixels);

public sealed record ComponentMetrics(PixelRect Bounds, int Border, PixelRect Icon, int Gap);

public sealed record FontEvidence(string Family, int Weight, string? FileSha256, bool Fallback = false);

/// <summary>Read-only checks on unscaled, top-left-origin captures. No filesystem access.</summary>
public static class RuntimeReview
{
    private const int MaxPixels = 4096 * 2160;

    public static RgbaImage DecodeCapture(ReadOnlySpan<byte> png, CancellationToken ct = default) =>
        Decode(png, ct, allowOpaqueRgb: false);

    internal static RgbaImage DecodeScreenshot(ReadOnlySpan<byte> png, CancellationToken ct) =>
        Decode(png, ct, allowOpaqueRgb: true);

    internal static RgbaImage Decode(ReadOnlySpan<byte> png, CancellationToken ct, bool allowOpaqueRgb,
        long remainingPixels = MaxPixels, int maxSide = 8192)
    {
        ct.ThrowIfCancellationRequested();
        if (png.Length > 40 * 1024 * 1024)
            throw Limit();
        if (png.Length < 33)
            throw new DocumentEngineException(ArtifactDescriptorContract.PngInvalid, "Truncated PNG capture.");
        var owned = png.ToArray();
        int width = BinaryPrimitives.ReadInt32BigEndian(owned.AsSpan(16));
        int height = BinaryPrimitives.ReadInt32BigEndian(owned.AsSpan(20));
        long start = Stopwatch.GetTimestamp();
        void Check()
        {
            ct.ThrowIfCancellationRequested();
            if (Stopwatch.GetElapsedTime(start) > TimeSpan.FromSeconds(15))
                throw Limit();
        }
        PngStructure.ValidateBounded(owned, width, height, ct, Check, 40 * 1024 * 1024,
            capture: true, allowOpaqueRgb: allowOpaqueRgb);
        if (width > maxSide || height > maxSide || (long)width * height > remainingPixels) throw Limit();
        var decoded = PngRgbaVerifier.DecodeCapture(owned, width, height, Check);
        return new RgbaImage(width, height, decoded.Rgba);
    }

    public static IReadOnlyList<RegionReview> Compare(RgbaImage expected, RgbaImage actual,
        IEnumerable<PixelRect> regions, byte tolerance = 0, CancellationToken ct = default)
    {
        if (expected.Width != actual.Width || expected.Height != actual.Height)
            throw Invalid("Compare captures at the same resolution.");
        var reports = new List<RegionReview>();
        foreach (var rect in Validate(actual, regions, ct))
        {
            using var left = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using var right = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            int changed = 0, maximum = 0;
            for (int y = 0; y < rect.Height; y++)
            {
                ct.ThrowIfCancellationRequested();
                var a = Row(expected, rect, y);
                var b = Row(actual, rect, y);
                left.AppendData(a);
                right.AppendData(b);
                for (int i = 0; i < a.Length; i += 4)
                {
                    int delta = 0;
                    for (int c = i; c < i + 4; c++)
                        delta = Math.Max(delta, Math.Abs(a[c] - b[c]));
                    maximum = Math.Max(maximum, delta);
                    if (delta > tolerance)
                        changed++;
                }
            }
            reports.Add(new(rect, changed, maximum, Convert.ToHexStringLower(left.GetHashAndReset()),
                Convert.ToHexStringLower(right.GetHashAndReset())));
        }
        return reports.AsReadOnly();
    }

    public static IReadOnlyList<SheetCell> ExtractIconGrid(RgbaImage sheet, int count,
        int transparentBorder = 1, byte alphaThreshold = 0, CancellationToken ct = default)
    {
        if (count is < 1 or > 64)
            throw Invalid("Expected 1 to 64 icons.");
        int side = (int)Math.Ceiling(Math.Sqrt(count));
        if (sheet.Width != sheet.Height || sheet.Width % side != 0)
            throw Invalid("Expected a square sheet divisible by the grid side.");
        int cell = sheet.Width / side;
        return Extract(sheet, Enumerable.Range(0, count).Select(i =>
            new PixelRect(i % side * cell, i / side * cell, cell, cell)), transparentBorder, alphaThreshold, ct);
    }

    public static IReadOnlyList<SheetCell> Extract(RgbaImage sheet, IEnumerable<PixelRect> cells,
        int transparentBorder = 1, byte alphaThreshold = 0, CancellationToken ct = default)
    {
        var results = new List<SheetCell>();
        foreach (var rect in Validate(sheet, cells, ct))
        {
            if (transparentBorder < 0 || 2L * transparentBorder >= Math.Min(rect.Width, rect.Height))
                throw Invalid("Border must leave a nonempty interior.");
            var data = new byte[rect.Width * rect.Height * 4];
            int visible = 0, violations = 0;
            for (int y = 0; y < rect.Height; y++)
            {
                ct.ThrowIfCancellationRequested();
                var row = Row(sheet, rect, y);
                row.CopyTo(data.AsSpan(y * rect.Width * 4));
                for (int x = 0; x < rect.Width; x++)
                {
                    if (row[x * 4 + 3] <= alphaThreshold)
                        continue;
                    visible++;
                    if (x < transparentBorder || y < transparentBorder ||
                        x >= rect.Width - transparentBorder || y >= rect.Height - transparentBorder)
                        violations++;
                }
            }
            results.Add(new(rect, new RgbaImage(rect.Width, rect.Height, data), violations, visible));
        }
        return results.AsReadOnly();
    }

    public static IReadOnlyList<string> CompareComponent(ComponentMetrics design, ComponentMetrics runtime,
        int tolerance = 0, bool checkPosition = true)
    {
        if (tolerance is < 0 or > 8192)
            throw Invalid("Invalid pixel tolerance.");
        CheckMetrics(design);
        CheckMetrics(runtime);
        var issues = new List<string>();
        void Check(string name, int a, int b)
        {
            if (Math.Abs(a - b) > tolerance)
                issues.Add(name);
        }
        var a = design.Bounds;
        var b = runtime.Bounds;
        if (checkPosition)
        {
            Check("left", a.X, b.X);
            Check("top", a.Y, b.Y);
        }
        Check("width", a.Width, b.Width);
        Check("height", a.Height, b.Height);
        Check("border", design.Border, runtime.Border);
        Check("gap", design.Gap, runtime.Gap);
        Check("iconWidth", design.Icon.Width, runtime.Icon.Width);
        Check("iconHeight", design.Icon.Height, runtime.Icon.Height);
        Check("insetX", design.Icon.X - a.X, runtime.Icon.X - b.X);
        Check("insetY", design.Icon.Y - a.Y, runtime.Icon.Y - b.Y);
        return issues.AsReadOnly();
    }

    public static string CompareFont(FontEvidence? design, FontEvidence? runtime)
    {
        if (design?.Family?.Length > DocumentLimits.MaxFontFamilyLength ||
            runtime?.Family?.Length > DocumentLimits.MaxFontFamilyLength)
            throw Limit();
        if (design?.Fallback == true || runtime?.Fallback == true)
            return "fallback";
        if (design is null || runtime is null || string.IsNullOrWhiteSpace(design.Family)
            || string.IsNullOrWhiteSpace(runtime.Family) || design.Weight is < 1 or > 1000
            || runtime.Weight is < 1 or > 1000)
            return "unknown";
        if (!string.Equals(design.Family, runtime.Family, StringComparison.OrdinalIgnoreCase)
            || design.Weight != runtime.Weight)
            return "different";
        if (design.FileSha256 is not { Length: 64 } a || runtime.FileSha256 is not { Length: 64 } b
            || !a.All(char.IsAsciiHexDigit) || !b.All(char.IsAsciiHexDigit))
            return "unknown";
        return string.Equals(a, b, StringComparison.OrdinalIgnoreCase) ? "match" : "different";
    }

    private static void CheckMetrics(ComponentMetrics metrics)
    {
        var b = metrics.Bounds;
        var i = metrics.Icon;
        if (!Inside(b, 8192, 8192) || !Inside(i, b.X + b.Width, b.Y + b.Height)
            || i.X < b.X || i.Y < b.Y || metrics.Border < 0 || metrics.Gap is < 0 or > 8192
            || 2L * metrics.Border >= Math.Min(b.Width, b.Height))
            throw Invalid("Invalid component or icon bounds.");
    }

    private static PixelRect[] Validate(RgbaImage image, IEnumerable<PixelRect> regions, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var rects = regions.Take(257).ToArray();
        if (rects.Length > 256 || (long)image.Width * image.Height > MaxPixels)
            throw Limit();
        if (rects.Length == 0 || rects.Any(r => !Inside(r, image.Width, image.Height)))
            throw Invalid("Specify nonempty rectangles inside the image.");
        if (rects.Sum(r => (long)r.Width * r.Height) > MaxPixels)
            throw Limit();
        return rects;
    }

    private static bool Inside(PixelRect r, int width, int height) =>
        r.X >= 0 && r.Y >= 0 && r.Width > 0 && r.Height > 0 &&
        r.Width <= width - r.X && r.Height <= height - r.Y;

    private static ReadOnlySpan<byte> Row(RgbaImage image, PixelRect r, int y) =>
        image.Pixels.Span.Slice(((r.Y + y) * image.Width + r.X) * 4, r.Width * 4);

    private static DocumentEngineException Limit() => new(EngineErrors.ResourceLimit, "Capture review budget exceeded.");
    private static DocumentEngineException Invalid(string message) => new(EngineErrors.InvalidArguments, message);
}
