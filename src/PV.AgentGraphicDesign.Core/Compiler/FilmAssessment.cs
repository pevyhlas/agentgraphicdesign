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
    private DesignResult AssessFilm(FilmPlan plan, FilmOptions options, DesignRequest request, string source,
        AssetPathPolicy paths, IPresentationRenderer presentation, CancellationToken ct)
    {
        if (plan.Frames.Length > 64) throw AssetManifest.Limit("decoded pairs", 64);
        if (request.Previous == null || string.IsNullOrWhiteSpace(options.Decoded) || options.MaxError is < 0 or > 255)
            throw Invalid("Use previous and expected with a separate decoded directory and maxError 0..255.");
        var strip = options.View == null ? null : new FilmStrip(plan, options.View);
        var master = Resolve(request.Previous);
        var decoded = Resolve(options.Decoded);
        var output = Resolve(request.Output!);
        if (AssetPaths.Overlaps(master, decoded) || AssetPaths.Overlaps(output, master) || AssetPaths.Overlaps(output, decoded))
            throw Invalid("Separate master, decoded and assessment directories.");
        Probe(master, ct, paths, true);
        Probe(decoded, ct, paths, true);
        long remaining = 1L << 30, pixels = 300_000_000;
        byte[] ReadBytes(string root, string name, long limit)
        {
            string path = Resolve(AssetPaths.Resolve(root, name));
            Probe(path, ct, paths);
            var data = AtomicDocumentFile.ReadAllBytesBounded(path, Math.Min(remaining, limit), ct);
            remaining -= data.Length;
            return data;
        }
        var bytes = ReadBytes(master, "index.json", 524288);
        if (Hash(bytes) != request.Expected) throw Invalid("Master index changed.");
        var index = Read<MasterIndex>(bytes);
        var film = plan.Source;
        if (index.Version != 1 || index.Source != source || index.Mode != "frames" ||
            index.Width != film.Width || index.Height != film.Height || index.Fps != film.Fps ||
            index.Start < 0 || index.Count is < 1 or > 1800 || index.Start > 1800 - index.Count ||
            index.Start > options.Start || index.Start + index.Count <= plan.Frames[^1].Frame)
            throw Invalid("Use the matching master for this source and range.");
        RgbaImage Decode(byte[] png)
        {
            var image = RuntimeReview.Decode(png, ct, true, pixels, 1920);
            pixels -= (long)image.Width * image.Height;
            if (image.Width != film.Width || image.Height != film.Height)
                throw Invalid("Decoded dimensions differ from the film.");
            return image;
        }
        var rows = new List<object>();
        var counts = new Dictionary<string, int> { ["compared"] = plan.Frames.Length };
        void Flag(string key) => counts[key] = counts.GetValueOrDefault(key) + 1;
        RgbaImage? previous = null;
        foreach (var frame in plan.Frames)
        {
            var name = FrameName(frame.Frame);
            var original = ReadBytes(master, name, AssetPipeline.MaxAssetBytes);
            if (Hash(original) != index.Files.GetValueOrDefault(name)) throw Invalid($"Changed master: {name}.");
            var reference = Decode(original);
            var input = ReadBytes(decoded, name, AssetPipeline.MaxAssetBytes);
            var observed = Decode(input);
            var a = reference.Pixels.Span;
            var b = observed.Pixels.Span;
            long delta = 0;
            int low = 255, high = 0;
            for (int i = 0; i < a.Length; i += 4)
            {
                if (i % 65536 == 0) ct.ThrowIfCancellationRequested();
                for (int c = 0; c < 3; c++) delta += Math.Abs(a[i + c] - b[i + c]);
                if (b[i + 3] != 255) throw Invalid("Decoded delivery must be opaque.");
                int luma = (54 * b[i] + 183 * b[i + 1] + 19 * b[i + 2]) / 256;
                low = Math.Min(low, luma);
                high = Math.Max(high, luma);
            }
            int samples = film.Width * film.Height * 3;
            bool failed = delta > (long)samples * options.MaxError;
            bool repeat = previous != null && previous.Pixels.Span.SequenceEqual(b);
            if (failed) Flag("loss");
            if (repeat) Flag("repeat");
            if (high - low < 32) Flag("lowContrast");
            if (frame.Local == 0 && frame.Shot.Length * 4 < film.Fps) Flag("shortShot");
            rows.Add(new
            {
                frame.Frame,
                frame.Shot.Key,
                sha256 = Hash(input),
                meanRgbError = (double)delta / samples,
                failed,
                repeat,
                lumaRange = high - low
            });
            strip?.Sample(frame, observed, Flag, ct);
            previous = observed;
        }
        foreach (var title in film.Overlays ?? [])
        {
            if (title.Graphic?.Kind != "title" || title.Start > plan.Frames[^1].Frame ||
                title.Start + title.Length <= options.Start) continue;
            if (title.Graphic.Size * 24 < film.Height) Flag("smallTitle");
            if (title.Length * 16 < title.Graphic.Text!.Length * film.Fps) Flag("fastTitle");
        }
        const string scope = "Decoded frames only. Inspect pacing, title readability, contrast, sound and mux timing separately.";
        bool pass = !counts.ContainsKey("loss");
        string verdict = pass ? "pass" : "fail";
        var files = new Dictionary<string, byte[]>();
        var report = JsonSerializer.SerializeToUtf8Bytes(new
        {
            version = 1,
            scope,
            source,
            master = request.Expected,
            options.Start,
            options.MaxError,
            film.Fps,
            verdict,
            counts,
            frames = rows,
            view = strip?.Finish(presentation, files, ct)
        }, JsonSyntax.Strict);
        files.Add("assessment.json", report);
        PublishDelivery(output, files, paths, ct);
        return new(new(Hash(report), "", verdict, rows.Count, rows.Count,
            pass ? [] : [new("film", "film.loss", $"{options.MaxError}", $"{counts["loss"]} frames over threshold", "decoded")],
            counts, true, [], [], [], [], [], 0, null, request.Output, [.. rows.Take(8)], ArtisticReview: scope), null);
    }
}
