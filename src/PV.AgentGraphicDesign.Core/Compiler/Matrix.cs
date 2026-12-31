using System.Buffers.Binary;
using System.Text.Json;
using PV.AgentGraphicDesign.Core.Assets;
using PV.AgentGraphicDesign.Core.Authoring;
using PV.AgentGraphicDesign.Core.Language;
using PV.AgentGraphicDesign.Core.Persistence;
using PV.AgentGraphicDesign.Core.Pixels;
using PV.AgentGraphicDesign.Core.Rendering;
using static PV.AgentGraphicDesign.Core.Compiler.DesignCompiler;

namespace PV.AgentGraphicDesign.Core.Compiler;

public sealed partial class DesignService
{
    private sealed record Cell(string Target, MatrixSize Size, PixelRect Area, string? Source, string[] Grounds, MatrixStyle? Rules);
    private sealed record CaptureFile(string File, string Sha256, int Width, int Height, string? Panel);
    private sealed record MatrixRow(string Target, string Status, string? Source, int Batch, MatrixSize Size,
        CaptureFile? Reference, CaptureFile? Actual, RegionReview? Delta, StyleCheck[] Styles,
        Readability? Reading, PixelRect? Crop, string? Detail, string? Difference, string? Weak, string Next);

    private static MatrixStyle? Style(MatrixStyle? style)
    {
        if (style == null) return null;
        if (style == new MatrixStyle() || style.Gap is < 0 or > 8192 || style.Weight is < 1 or > 1000 ||
            style.FontSize is < 1 or > 8192 || style.Font is { } font &&
            (font.Length > 80 || string.IsNullOrWhiteSpace(font) || font.Any(char.IsControl)))
            throw Invalid("Use nonempty style evidence with gap, font, fontSize, weight or color.");
        return style.Color == null ? style : style with { Color = ReviewColor.ParseOpaque(style.Color) };
    }

    private static Cell[] ExpandMatrix(CaptureMatrix matrix)
    {
        if (matrix.Version != 1 || matrix.Subjects.Count is < 1 or > 128)
            throw Invalid("Use matrix v1 with 1..128 subjects.");
        var cells = new SortedDictionary<string, Cell>(StringComparer.Ordinal);
        long analysis = 0;
        foreach (var (name, subject) in matrix.Subjects)
        {
            Simple(name);
            if (subject == null || subject.Sizes.Count == 0 || subject.Themes.Length == 0 || subject.States.Length == 0 ||
                (long)subject.Sizes.Count * subject.Themes.Length * subject.States.Length > 128 - cells.Count ||
                subject.Source is { } label && (string.IsNullOrWhiteSpace(label) || label.Length > 160 || label.Any(char.IsControl)))
                throw Invalid("Use 1..128 total cells and short source labels.");
            foreach (var axis in new[] { subject.Themes, subject.States })
            {
                foreach (var key in axis) Simple(key);
                if (axis.Distinct().Count() != axis.Length) throw Invalid("Duplicate axis key.");
            }
            if (subject.Analyze?.Length is 0 or > 4 || subject.Analyze?.Any(g => g == null || g.Length > 128) == true)
                throw Invalid("Specify 1..4 short opaque analysis grounds.");
            string[] grounds = subject.Analyze?.Select(ReviewColor.ParseOpaque).ToArray() ?? [];
            if (grounds.Distinct().Count() != grounds.Length) throw Invalid("Use distinct analysis grounds.");
            var rules = Style(subject.Rules);
            foreach (var (key, size) in subject.Sizes)
            {
                Simple(key);
                if (size == null || size.Width is < 1 or > 8192 || size.Height is < 1 or > 8192 ||
                    (long)size.Width * size.Height > 4096 * 2160)
                    throw Invalid("Expected bounded capture dimensions in physical pixels.");
                var area = size.Region ?? new MatrixRegion(0, 0, size.Width, size.Height);
                if (area.X < 0 || area.Y < 0 || area.Width <= 0 || area.Height <= 0 ||
                    area.Width > size.Width - area.X || area.Height > size.Height - area.Y)
                    throw Invalid("Use a nonempty region within the declared size.");
                var rect = new PixelRect(area.X, area.Y, area.Width, area.Height);
                foreach (var theme in subject.Themes)
                    foreach (var state in subject.States)
                    {
                        var target = JsonSyntax.Name($"{name}.{key}.{theme}.{state}", "matrix");
                        if (grounds.Length > 0 && (analysis += 2L * area.Width * area.Height * (1 + grounds.Length)) > 16777216)
                            throw new DocumentEngineException(EngineErrors.ResourceLimit, "Matrix analysis exceeds 16,777,216 weighted pixels.");
                        cells.Add(target, new(target, size, rect, subject.Source, grounds, rules));
                    }
            }
        }
        foreach (var map in new[] { matrix.Reference, matrix.Actual })
            foreach (var (key, pin) in map)
            {
                if (!cells.ContainsKey(key) || pin == null || !pin.File.EndsWith(".png", StringComparison.Ordinal) ||
                    pin.Sha256.Length != 64 || !pin.Sha256.All(char.IsAsciiHexDigitLower))
                    throw Invalid("Bind known matrix keys to .png files with lowercase SHA-256 pins.");
                Style(pin.Style);
            }
        return [.. cells.Values];
    }

    private DesignResult Matrix(DesignRequest request, CancellationToken ct)
    {
        if (!request.Source.EndsWith(".matrix.json", StringComparison.Ordinal) || request.Target != null ||
            request.Input != null || request.Edits != null || request.Previous != null || request.Expected != null ||
            request.Preview || request.Compare != null || request.Widths != null || request.Themes != null || request.States != null)
            throw Invalid("Use matrix FILE.matrix.json with optional -o NEW. See guide matrix.");
        var paths = new AssetPathPolicy();
        var source = Resolve(request.Source);
        Probe(source, ct, paths);
        var root = Path.GetDirectoryName(source)!;
        var bytes = AtomicDocumentFile.ReadAllBytesBounded(source, 262144, ct);
        var matrix = Read<CaptureMatrix>(bytes);
        var cells = ExpandMatrix(matrix);
        var destination = request.Output == null ? null : Path.TrimEndingDirectorySeparator(Resolve(request.Output));
        string Local(string directory, string relative)
        {
            if (relative.Split('/').Any(s => s is "" or ".")) throw Invalid("Use canonical relative paths.");
            var file = Resolve(AssetPaths.Resolve(directory, relative));
            if (destination != null && AssetPaths.Overlaps(destination, file))
                throw Invalid("Keep the gallery separate from capture paths.");
            return file;
        }
        var before = matrix.ReferenceRoot == null ? root : Local(root, matrix.ReferenceRoot);
        var after = matrix.ActualRoot == null ? root : Local(root, matrix.ActualRoot);
        Probe(before, ct, paths, directory: true, required: false);
        Probe(after, ct, paths, directory: true, required: false);
        long encoded = 0, output = 0;
        var files = new Dictionary<string, byte[]>();
        void Add(string name, byte[] data)
        {
            if (data.Length > AssetPipeline.MaxAssetBytes)
                throw AssetManifest.Limit($"matrix file {name} bytes", AssetPipeline.MaxAssetBytes);
            if ((output += data.Length) > AssetPipeline.MaxOutputBytes)
                throw AssetManifest.Limit("matrix output bytes", AssetPipeline.MaxOutputBytes);
            files.Add(name, data);
        }
        byte[]? LoadPin(string directory, MatrixPin? pin, string target)
        {
            if (pin == null) return null;
            var file = Local(directory, pin.File);
            if (!Probe(file, ct, paths, required: false)) return null;
            var data = AtomicDocumentFile.ReadAllBytesBounded(file, Math.Min(40 * 1024 * 1024, 67108864 - encoded), ct);
            encoded += data.Length;
            if (Hash(data) != pin.Sha256) throw Invalid($"{target}: SHA-256 mismatch for {pin.File}. Check the capture.");
            return data;
        }
        const int maxPixels = 4096 * 2160;
        static long Area(byte[]? data)
        {
            if (data == null) return 0;
            if (data.Length < 33) throw Invalid("Truncated matrix PNG.");
            var w = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(16));
            var h = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(20));
            if (w is < 1 or > 8192 || h is < 1 or > 8192 || (long)w * h > maxPixels)
                throw Invalid("Invalid matrix PNG dimensions.");
            return (long)w * h;
        }
        int batch = 1, count = 0;
        long pixels = 0;
        var rows = new List<MatrixRow>();
        var findings = new List<Finding>();
        foreach (var cell in cells)
        {
            ct.ThrowIfCancellationRequested();
            var key = cell.Target;
            var left = matrix.Reference.GetValueOrDefault(key);
            var right = matrix.Actual.GetValueOrDefault(key);
            var a = LoadPin(before, left, key);
            var b = LoadPin(after, right, key);
            var area = Area(a) + Area(b);
            if (count == 32 || pixels + area > 33554432)
            {
                if (++batch > 4) throw AssetManifest.Limit("matrix batches", 4);
                pixels = count = 0;
            }
            pixels += area;
            count++;
            var id = FormattableString.Invariant($"case-{rows.Count + 1:D3}");
            var row = ReviewPair(cell, batch, id, left, right, a, b, destination == null ? null : Add, ct);
            rows.Add(row);
            if (row.Status is not ("match" or "style" or "incomplete"))
                findings.Add(new(key, "matrix." + row.Status, row.Next, row.Status, cell.Source ?? key,
                    row.Status is "missing" or "dimensions"));
            foreach (var check in row.Styles.Where(s => s.Result != "match"))
                findings.Add(new(key, "matrix.style." + check.Field, check.Expected, check.Actual ?? "missing",
                    cell.Source ?? key, check.Result == "missing"));
        }
        rows = [.. rows.OrderBy(r => r.Status == "match" ? 2 : r.Status == "missing" ? 0 : 1)];
        var verdict = Verdict(findings);
        var counts = rows.GroupBy(r => r.Status).ToDictionary(g => g.Key, g => g.Count());
        counts["batches"] = batch;
        if (destination != null)
        {
            var html = MatrixGallery(rows, verdict, batch);
            if (html.Length > 1024 * 1024) throw AssetManifest.Limit("gallery bytes", 1024 * 1024);
            Add("index.html", html);
        }
        var index = JsonSerializer.SerializeToUtf8Bytes(new
        {
            version = 1,
            manifestSha256 = Hash(bytes),
            verdict,
            counts,
            findings,
            cases = rows,
            files = files.ToDictionary(f => f.Key, f => Hash(f.Value))
        }, JsonSyntax.Strict);
        if (index.Length > 1024 * 1024) throw AssetManifest.Limit("matrix index bytes", 1024 * 1024);
        var summary = rows.Select(r => (object)new
        {
            r.Target,
            r.Status,
            r.Source,
            r.Batch,
            changedPixels = r.Delta?.ChangedPixels,
            expectedSize = r.Size,
            reference = r.Reference == null ? null : new { r.Reference.Width, r.Reference.Height },
            actual = r.Actual == null ? null : new { r.Actual.Width, r.Actual.Height },
            styles = r.Styles.Where(s => s.Result != "match"),
            advisories = r.Reading?.Advisories,
            contrast = r.Reading?.Contrast,
            r.Detail,
            r.Difference,
            r.Weak,
            r.Next
        }).ToArray();
        var report = new DesignReport(Hash(index), "", verdict, rows.Count(r => r.Delta != null), rows.Count, [.. findings],
            counts, destination != null, [], [.. rows.Where(r => r.Delta?.ChangedPixels > 0).Select(r => r.Target)],
            [], [], [], 0, null, request.Output, summary,
            ArtisticReview: "Compare matching capture conditions. Style evidence is supplied; readability is advisory.");
        if (JsonSerializer.SerializeToUtf8Bytes(report, JsonSerializerOptions.Web).Length > 512 * 1024)
            throw AssetManifest.Limit("matrix report bytes", 512 * 1024);
        ct.ThrowIfCancellationRequested();
        if (destination != null)
        {
            Add("index.json", index);
            PublishDelivery(destination, files, paths, ct);
        }
        return new(report, null);
    }
}
