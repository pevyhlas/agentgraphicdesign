using System.Buffers.Binary;
using System.Globalization;
using PV.AgentGraphicDesign.Core.Authoring;
using PV.AgentGraphicDesign.Core.Language;
using PV.AgentGraphicDesign.Core.Pixels;
using PV.AgentGraphicDesign.Core.Rendering;
using static PV.AgentGraphicDesign.Core.Compiler.DesignCompiler;

namespace PV.AgentGraphicDesign.Core.Compiler;

public sealed partial class DesignService
{
    private sealed record StyleCheck(string Field, string Expected, string? Reference, string? Actual, string Result);
    private sealed record GroundReading(string Background, double? ReferencePercent, double? ActualPercent);
    private sealed record Readability(PixelRect Region, RasterLegibility.Measures Reference, RasterLegibility.Measures Actual,
        GroundReading[] Contrast, string[] Advisories);

    private static StyleCheck[] CheckStyles(MatrixStyle? rules, MatrixStyle? left, MatrixStyle? right)
    {
        if (rules == null) return [];
        List<StyleCheck> results = [];
        void Check(string field, object? expected, object? before, object? after)
        {
            if (expected == null) return;
            static string? Value(object? raw) => raw == null ? null : Convert.ToString(raw, CultureInfo.InvariantCulture);
            results.Add(new(field, Value(expected)!, Value(before), Value(after),
                after == null ? "missing" : expected.Equals(after) ? "match" : "different"));
        }
        Check("gap", rules.Gap, left?.Gap, right?.Gap);
        Check("font", rules.Font, left?.Font, right?.Font);
        Check("fontSize", rules.FontSize, left?.FontSize, right?.FontSize);
        Check("weight", rules.Weight, left?.Weight, right?.Weight);
        Check("color", rules.Color, left?.Color, right?.Color);
        return [.. results];
    }

    private static Readability ReadPair(RgbaImage a, RgbaImage b, PixelRect area, string[] grounds,
        Action<int> mark, CancellationToken ct)
    {
        RgbaImage Crop(RgbaImage image) => area.Width == image.Width && area.Height == image.Height
            ? image : RuntimeReview.Extract(image, [area], 0, ct: ct)[0].Image;
        var left = RasterLegibility.Measure(Crop(a), grounds, ct);
        var right = RasterLegibility.Measure(Crop(b), grounds, ct, mark);
        static double? Percent(RasterLegibility.Measures m, int i) =>
            m.Grounds[i].BelowThree is int n ? Math.Round(100d * n / m.ForegroundPixels, 2) : null;
        List<string> notes = [];
        void Note(string label, int? before, int? after)
        {
            if (before == null || after == null)
            {
                if (after > 0) notes.Add("uncompared:" + label);
                return;
            }
            if (after > 0) notes.Add((before > 0 ? "persistent:" : "new:") + label);
            else if (before > 0) notes.Add("resolved:" + label);
        }
        if (left.Unavailable != null) notes.Add("reference:" + left.Unavailable);
        if (right.Unavailable != null) notes.Add("actual:" + right.Unavailable);
        Note("thin-runs", left.SinglePixelRuns, right.SinglePixelRuns);
        Note("narrow-gaps", left.SinglePixelGaps, right.SinglePixelGaps);
        var contrast = grounds.Select((g, i) =>
        {
            Note("low-contrast:" + g, left.Grounds[i].BelowThree, right.Grounds[i].BelowThree);
            return new GroundReading(g, Percent(left, i), Percent(right, i));
        }).ToArray();
        return new(area, left, right, contrast, [.. notes]);
    }

    // Called only on already validated, decoded bytes. All accepted metadata precedes IDAT.
    // Drop whole EXIF chunks in a separate panel so viewers cannot rotate the raw-coordinate overlay.
    private static byte[]? StoredOrientationPanel(byte[] png)
    {
        int start = 0;
        using var panel = new MemoryStream();
        for (int offset = 8; offset < png.Length;)
        {
            int next = offset + 12 + BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(offset));
            var type = png.AsSpan(offset + 4, 4);
            if (type.SequenceEqual("IDAT"u8)) break;
            if (type.SequenceEqual("eXIf"u8))
            {
                panel.Write(png.AsSpan(start, offset - start));
                start = next;
            }
            offset = next;
        }
        if (start == 0) return null;
        panel.Write(png.AsSpan(start));
        return panel.ToArray();
    }

    private MatrixRow ReviewPair(Cell cell, int batch, string id, MatrixPin? left, MatrixPin? right,
        byte[]? a, byte[]? b, Action<string, byte[]>? save, CancellationToken ct)
    {
        var size = cell.Size;
        RgbaImage? Decode(byte[]? bytes) => bytes == null ? null : RuntimeReview.DecodeScreenshot(bytes, ct);
        var prior = Decode(a);
        var current = Decode(b);
        CaptureFile? Save(string suffix, RgbaImage? image, MatrixPin? pin, byte[]? bytes)
        {
            if (image == null) return null;
            var file = id + suffix + ".png";
            save?.Invoke(file, bytes!);
            string? panel = null;
            if (save != null && StoredOrientationPanel(bytes!) is { } view)
            {
                panel = id + suffix + "-panel.png";
                save(panel, view);
            }
            return new(file, pin!.Sha256, image.Width, image.Height, panel);
        }
        var reference = Save("-before", prior, left, a);
        var actual = Save("-after", current, right, b);
        var styles = CheckStyles(cell.Rules, Style(left?.Style), Style(right?.Style));
        RegionReview? delta = null;
        Readability? reading = null;
        PixelRect? crop = null;
        string? detail = null, difference = null, weak = null;
        MatrixRow Result(string status, string next)
        {
            if (status is "changed" or "missing" or "dimensions" && styles.Any(s => s.Result == "different"))
                next += " Correct the reported style differences.";
            return new(cell.Target, status, cell.Source, batch, size,
                reference, actual, delta, styles, reading, crop, detail, difference, weak, next);
        }
        if (prior == null || current == null)
            return Result("missing", "Supply the pinned " + (prior == null && current == null ? "reference and actual" :
                prior == null ? "reference" : "actual") + " capture.");
        if (prior.Width != size.Width || prior.Height != size.Height || current.Width != size.Width || current.Height != size.Height)
            return Result("dimensions", "Recapture both sides at the declared pixel size and scale.");

        var full = new PixelRect(0, 0, size.Width, size.Height);
        var area = cell.Area;
        delta = RuntimeReview.Compare(prior, current, [full], 0, ct)[0];
        string Image(string suffix, RgbaImage image)
        {
            if (renderer is not IPresentationRenderer encoder) throw Invalid("Matrix diagnostics require presentation rendering.");
            var box = new PixelBox(0, 0, image.Width, image.Height);
            var plate = new DrawPlate(image, box, box, 0, 0, box.Width, box.Height);
            var png = encoder.Encode(new(box.Width, box.Height, null, [plate], []), "png", 100, ct);
            var file = id + suffix + ".png";
            save!(file, png);
            return file;
        }
        int focusX = area.X, focusY = area.Y;
        if (cell.Grounds.Length > 0)
        {
            byte[]? mask = save == null ? null : new byte[area.Width * area.Height * 4];
            bool marked = false;
            reading = ReadPair(prior, current, area, cell.Grounds, index =>
            {
                if (!marked)
                {
                    focusX = area.X + index % area.Width;
                    focusY = area.Y + index / area.Width;
                    marked = true;
                }
                if (mask != null) Mark(mask, index, 255, 164, 0);
            }, ct);
            if (marked && mask != null) weak = Image("-weak", new(area.Width, area.Height, mask));
        }
        if (save != null)
        {
            if (delta.ChangedPixels > 0)
            {
                var mask = new byte[size.Width * size.Height * 4];
                var l = prior.Pixels.Span;
                var r = current.Pixels.Span;
                bool first = true;
                for (int i = 0; i < mask.Length; i += 4)
                {
                    if ((i & 65535) == 0) ct.ThrowIfCancellationRequested();
                    if (l.Slice(i, 4).SequenceEqual(r.Slice(i, 4))) continue;
                    if (first)
                    {
                        focusX = i / 4 % size.Width;
                        focusY = i / 4 / size.Width;
                        first = false;
                    }
                    Mark(mask, i / 4, 255, 0, 96);
                }
                difference = Image("-difference", new(size.Width, size.Height, mask));
            }
            int width = Math.Min(160, size.Width), height = Math.Min(160, size.Height);
            crop = new(Math.Clamp(focusX - width / 2, 0, size.Width - width),
                Math.Clamp(focusY - height / 2, 0, size.Height - height), width, height);
            detail = Image("-detail", RuntimeReview.Extract(current, [crop.Value], 0, ct: ct)[0].Image);
        }
        if (delta.ChangedPixels > 0) return Result("changed", "Inspect the difference and confirm the state, theme and scale.");
        if (styles.Any(c => c.Result == "different")) return Result("style", "Check the reported style fields against project rules.");
        if (styles.Any(c => c.Result == "missing")) return Result("incomplete", "Supply missing runtime style observations.");
        return Result("match", reading?.Advisories.Length > 0 ? "Inspect the foreground at display size." : "Check artistic fit in context.");
    }

    private static void Mark(byte[] pixels, int index, byte red, byte green, byte blue)
    {
        int offset = 4 * index;
        pixels[offset] = red;
        pixels[offset + 1] = green;
        pixels[offset + 2] = blue;
        pixels[offset + 3] = 255;
    }
}
