using System.Text.Json;
using PV.AgentGraphicDesign.Core.Assets;
using PV.AgentGraphicDesign.Core.Authoring;
using PV.AgentGraphicDesign.Core.Language;
using PV.AgentGraphicDesign.Core.Persistence;
using PV.AgentGraphicDesign.Core.Rendering;
using static PV.AgentGraphicDesign.Core.Compiler.DesignCompiler;

namespace PV.AgentGraphicDesign.Core.Compiler;

public sealed partial class DesignService
{
    private sealed record DeliveryFile(string File, int Width, int Height, string Format, int? Quality, string Sha256, int Bytes);
    private sealed record DeliveryJob(string File, string Format, int? Quality, Presentation Plan,
        string? Group = null, string[]? Grounds = null);

    private DesignResult Delivery(DesignRequest request, CancellationToken ct)
    {
        var export = request.Action == "export";
        if (!export && request.Action != "check" || export != (request.Output != null) || request.Target != null ||
            request.Input != null || request.Edits != null || request.Previous != null || request.Expected != null ||
            request.Preview || request.Compare != null || request.Widths != null || request.Themes != null || request.States != null)
            throw Invalid("Use check FILE.delivery.json or export FILE.delivery.json -o NEW.");
        var paths = new AssetPathPolicy();
        var source = Resolve(request.Source);
        Probe(source, ct, paths);
        var root = Path.GetDirectoryName(source)!;
        var bytes = AtomicDocumentFile.ReadAllBytesBounded(source, 262144, ct);
        var recipe = Read<DeliveryRecipe>(bytes);
        if (recipe.Version != 1 || recipe.Inputs.Count is < 1 or > 64 || recipe.Outputs?.Count is 0 or > 32 ||
            recipe.Comparisons?.Count is 0 or > 32 || recipe.Board == null && recipe.Outputs == null && recipe.Comparisons == null)
            throw Invalid("Use delivery v1 with 1..64 inputs, 1..32 outputs, a board or 1..32 comparisons.");
        var images = new Dictionary<string, RgbaImage>();
        long encoded = 0, remainingDecodePixels = 33554432, compared = 0;
        foreach (var (key, pin) in recipe.Inputs.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            Simple(key);
            if (pin == null || !pin.File.EndsWith(".png", StringComparison.Ordinal))
                throw Invalid($"{key}: expected a relative .png file and sha256.");
            var path = Resolve(AssetPaths.Resolve(root, pin.File));
            Probe(path, ct, paths);
            var data = AtomicDocumentFile.ReadAllBytesBounded(path, Math.Min(40 * 1024 * 1024, 67108864 - encoded), ct);
            encoded += data.Length;
            if (Hash(data) != pin.Sha256) throw Invalid($"{key}: SHA-256 mismatch. Verify the input before updating the pin.");
            var image = RuntimeReview.Decode(data, ct, pin.Screenshot, remainingDecodePixels);
            remainingDecodePixels -= (long)image.Width * image.Height;
            images.Add(key, image);
        }
        var layout = new DeliveryLayout(images, ct);
        var jobs = new List<DeliveryJob>();
        var findings = new List<Finding>();
        var rows = new List<object>();
        foreach (var (key, pair) in (recipe.Comparisons ?? []).OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            JsonSyntax.Name(key, "comparisons");
            if (pair == null) throw Invalid("Expected paired inputs.");
            var expected = layout.Image(pair.Reference);
            var actual = layout.Image(pair.Actual);
            int area = expected.Width * expected.Height;
            if (pair.Allow < 0 || pair.Allow > area) throw Invalid("Invalid comparison allowance.");
            if ((compared += area) > 33554432)
                throw new DocumentEngineException(EngineErrors.ResourceLimit, "Comparison budget exceeded.");
            var delta = RuntimeReview.Compare(expected, actual, [new(0, 0, expected.Width, expected.Height)], pair.Tolerance, ct)[0];
            if (delta.ChangedPixels > pair.Allow)
                findings.Add(new(key, "capture.pixels", $"at most {pair.Allow}", $"{delta.ChangedPixels}", pair.Actual));
            rows.Add(new { target = key, pair, delta });
        }
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long analysisWork = 0;
        if (recipe.Gallery != null && (string.IsNullOrWhiteSpace(recipe.Gallery) || recipe.Gallery.Length > 120 ||
            recipe.Gallery.Any(char.IsControl) || recipe.Outputs == null && recipe.Board == null))
            throw Invalid("Use a gallery title of 1..120 characters and include outputs or a board.");
        foreach (var (key, output) in (recipe.Outputs ?? []).OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            Simple(key);
            if (!names.Add(key) || output == null || output.Layers.Length is < 1 or > 16 ||
                output.Layers.Any(l => l == null || !recipe.Inputs.TryGetValue(l.Input, out var input) || input.Screenshot) ||
                output.Widths.Length is < 1 or > 16 || output.Widths.Any(w => w is < 1 or > 8192) ||
                output.Widths.Distinct().Count() != output.Widths.Length ||
                output.Format is not ("png" or "webp" or "jpeg") ||
                (output.Format == "png" ? output.Quality != null : output.Quality is not (>= 1 and <= 100)))
                throw Invalid($"{key}: use distinct names, 1..16 artwork layers and widths, png or jpeg/webp with quality 1..100.");
            var densities = output.Densities ?? [1];
            if (output.Analyze != null && (output.Format != "png" || output.Analyze.Length is < 1 or > 4))
                throw Invalid("Analyze a PNG group against 1..4 opaque backgrounds.");
            var grounds = output.Analyze?.Select(ReviewColor.ParseOpaque).ToArray();
            if (grounds != null && grounds.Distinct().Count() != grounds.Length)
                throw Invalid("Use distinct analysis grounds.");
            if (densities.Length is < 1 or > 4 || densities.Any(d => d is < 1 or > 4) || densities.Distinct().Count() != densities.Length)
                throw Invalid("Use distinct densities 1..4.");
            var byWidth = new SortedDictionary<int, string>();
            foreach (var width in output.Widths.Order())
            {
                var css = new List<string>();
                foreach (var d in densities.Order())
                {
                    int pixels = width * d;
                    if (pixels > 8192) throw new DocumentEngineException(EngineErrors.ResourceLimit, "Width times density exceeds 8192.");
                    string file = $"{key}-{pixels}.{output.Format}";
                    if (byWidth.TryAdd(pixels, file))
                    {
                        if (jobs.Count >= 128) throw new DocumentEngineException(EngineErrors.ResourceLimit, "Use at most 128 rendition files.");
                        AssetPaths.Resolve(root, file);
                        var plan = layout.Compose(output, pixels);
                        if (grounds != null)
                        {
                            // Reserve each distinct rendition before encoding any jobs.
                            long area = (long)plan.Width * plan.Height;
                            if (area > remainingDecodePixels)
                                throw new DocumentEngineException(EngineErrors.ResourceLimit,
                                    "Inputs and analyzed renditions exceed 33,554,432 decode pixels. Split the recipe.");
                            remainingDecodePixels -= area;
                            if (area > 4194304 || (analysisWork += area * (1 + grounds.Length)) > 16777216)
                                throw new DocumentEngineException(EngineErrors.ResourceLimit,
                                    "Split analysis: 4,194,304 pixels per image, 16,777,216 including grounds.");
                        }
                        jobs.Add(new(file, output.Format, output.Quality, plan, key, grounds));
                    }
                    css.Add($"url(\"{file}\") {d}x");
                }
                rows.Add(new { target = key, width, imageSet = $"image-set({string.Join(", ", css)})" });
            }
            rows.Add(new { target = key, srcset = string.Join(", ", byWidth.Select(p => $"{p.Value} {p.Key}w")) });
        }
        if (recipe.Board != null)
        {
            var (plan, cells) = layout.Matrix(recipe.Board);
            jobs.Add(new("board.png", "png", null, plan));
            rows.Add(new { file = "board.png", cells });
        }
        var files = new List<DeliveryFile>();
        var readings = new List<Reading>();
        var payload = new Dictionary<string, byte[]>();
        long total = 0;
        foreach (var job in jobs)
        {
            ct.ThrowIfCancellationRequested();
            if (renderer is not IPresentationRenderer presentation) throw Invalid("Renderer lacks presentation support.");
            var data = presentation.Encode(job.Plan, job.Format, job.Quality ?? 100, ct);
            if (data.Length > AssetPipeline.MaxAssetBytes || (total += data.Length) > AssetPipeline.MaxOutputBytes)
                throw new DocumentEngineException(EngineErrors.ResourceLimit, "Presentation byte budget exceeded.");
            files.Add(new(job.File, job.Plan.Width, job.Plan.Height, job.Format, job.Quality, Hash(data), data.Length));
            if (job.Grounds != null)
            {
                var raster = RuntimeReview.Decode(data, ct, allowOpaqueRgb: false,
                    remainingPixels: (long)job.Plan.Width * job.Plan.Height);
                if (raster.Width != job.Plan.Width || raster.Height != job.Plan.Height)
                    throw Invalid("Encoded dimensions disagree with the presentation plan.");
                readings.Add(new(job.Group!, job.File, raster.Width, RasterLegibility.Measure(raster, job.Grounds, ct)));
            }
            if (export) payload.Add(job.File, data);
        }
        var reviews = CompareSizes(readings);
        rows.AddRange(reviews);
        if (recipe.Gallery != null)
        {
            var html = Gallery(recipe.Gallery, files, reviews);
            if (html.Length > 524288) throw new DocumentEngineException(EngineErrors.ResourceLimit, "Gallery exceeds 512 KiB.");
            total += html.Length;
            rows.Add(new { file = "index.html", sha256 = Hash(html), bytes = html.Length });
            if (export) payload.Add("index.html", html);
        }
        var index = JsonSerializer.SerializeToUtf8Bytes(new { version = 1, recipeSha256 = Hash(bytes), files, cases = rows }, JsonSyntax.Strict);
        if (index.Length > 524288 || total + index.Length > AssetPipeline.MaxOutputBytes)
            throw new DocumentEngineException(EngineErrors.ResourceLimit, "Delivery index exceeds budget.");
        var saved = export && findings.Count == 0;
        if (saved)
        {
            payload.Add("index.json", index);
            PublishDelivery(request.Output!, payload, paths, ct);
        }
        rows.AddRange(files);
        return new(new(Hash(index), "", Verdict(findings), rows.Count, rows.Count, [.. findings],
            new Dictionary<string, int> { ["files"] = files.Count, ["comparisons"] = recipe.Comparisons?.Count ?? 0 },
            saved, [], [], [], [], [], 0, null, saved ? request.Output : null, [.. rows],
            ArtisticReview: "Inspect crops and legibility. Presentation resampling and lossy formats can change pixels. Pins establish byte identity only."), null);
    }

    private void PublishDelivery(string output, Dictionary<string, byte[]> payload, AssetPathPolicy paths, CancellationToken ct)
        => PublishFiles(output, paths, ct, stage =>
        {
            foreach (var (file, data) in payload)
            {
                ct.ThrowIfCancellationRequested();
                WriteChecked(Resolve(AssetPaths.Resolve(stage, file)), data, ct);
            }
            return payload.Keys;
        });

    private void PublishFiles(string output, AssetPathPolicy paths, CancellationToken ct,
        Func<string, IEnumerable<string>> produce)
    {
        var destination = Path.TrimEndingDirectorySeparator(Resolve(output));
        if (destination.EndsWith(".lock", StringComparison.OrdinalIgnoreCase) ||
            destination.EndsWith(".exceptions.json", StringComparison.OrdinalIgnoreCase) ||
            destination.EndsWith(".theme.json", StringComparison.OrdinalIgnoreCase) ||
            Probe(destination, ct, paths, true, false))
            throw Invalid("Use a fresh non-reserved delivery directory.");
        var parent = Path.GetDirectoryName(destination)!;
        Probe(parent, ct, paths, true);
        paths.CheckOutputAliases(parent, destination, ct);
        paths.PreparePublication(destination, ct);
        var stage = Resolve(Path.Combine(parent, ".agd-" + Guid.NewGuid().ToString("N")));
        if (Probe(stage, ct, paths, true, false)) throw Invalid("Staging directory collision.");
        Directory.CreateDirectory(stage);
        try
        {
            var files = produce(stage);
            paths.Invalidate();
            paths.CheckOutputAliases(parent, destination, ct);
            foreach (var file in files) Probe(Path.Combine(stage, file), ct, paths);
            ct.ThrowIfCancellationRequested();
            Directory.Move(stage, destination);
        }
        finally { if (Directory.Exists(stage)) Directory.Delete(stage, true); }
    }
}
