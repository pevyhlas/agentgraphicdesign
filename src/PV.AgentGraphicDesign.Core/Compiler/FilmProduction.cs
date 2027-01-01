using System.Security.Cryptography;
using System.Text.Json;
using PV.AgentGraphicDesign.Core.Assets;
using PV.AgentGraphicDesign.Core.Language;
using PV.AgentGraphicDesign.Core.Rendering;
using static PV.AgentGraphicDesign.Core.Compiler.DesignCompiler;

namespace PV.AgentGraphicDesign.Core.Compiler;

public sealed partial class DesignService
{
    private DesignResult ProduceFilm(FilmPlan plan, FilmOptions options, string output,
        Func<FilmPin, RgbaImage?> load, Dictionary<FilmOverlay, RgbaImage[]> overlays,
        byte[]? wave, IPresentationRenderer renderer, string revision, Func<string, string, byte[]?> reuse,
        AssetPathPolicy paths, CancellationToken ct)
    {
        var film = plan.Source;
        var frames = plan.Frames;
        var movie = options.Mode == "avi";
        const string warning = "Motion JPEG quality 90 is lossy. Use frames for lossless PNGs.";
        var hashes = new Dictionary<string, string>();
        var fingerprints = new Dictionary<string, string>();
        int reused = 0;
        bool master = options.Mode == "master";
        long maximum = master ? 8L << 30 : MotionJpeg.Limit;
        long remaining = maximum;
        var draw = new FilmWork(master);
        var reads = new FilmBudget("checkpoint reads", 1L << 30, 8L << 30);
        var writes = new FilmBudget("checkpoint writes", 1L << 30, 8L << 30);
        var receipts = new List<object>();
        var ranges = frames.Chunk(master ? 64 : frames.Length).ToArray();
        var resume = options.Resume ?? [];
        static string Part(int start) => FormattableString.Invariant($"part-{start:D4}");
        if (options.Resume != null && (options.Checkpoints == null || resume.Count == 0 ||
            resume.Any(p => p.Value == null || !ranges.Any(r => Part(r[0].Frame) == p.Key))))
            throw Invalid("Supply checkpoints and a map of part names to independently trusted index hashes.");
        void Write(string stage, string name, byte[] bytes)
        {
            if ((remaining -= bytes.Length) < 0) throw AssetManifest.Limit("film bytes", maximum);
            WriteChecked(Resolve(AssetPaths.Resolve(stage, name)), bytes, ct);
            hashes.Add(name, Hash(bytes));
        }
        PublishFiles(output, paths, ct, stage =>
        {
            var path = Resolve(AssetPaths.Resolve(stage, "movie.avi"));
            using (var stream = movie ? new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite) : null)
            using (var avi = stream == null ? null : new MotionJpeg(stream, film.Width, film.Height, film.Fps, frames.Length, wave))
            {
                RgbaImage? previous = null, outgoing = null;
                foreach (var range in ranges)
                {
                    int start = range[0].Frame;
                    string part = Part(start);
                    var directory = options.Checkpoints == null ? null : Resolve(AssetPaths.Resolve(Resolve(options.Checkpoints), part));
                    draw.Begin();
                    reads.Begin();
                    writes.Begin();
                    var resumed = resume.TryGetValue(part, out var expected);
                    var fromPart = resumed ? ReadMaster(new("film", "", Output: output, Previous: directory, Expected: expected),
                        paths, ct, reads, start, range.Length) : null;
                    if (directory != null && !resumed) PublishFiles(directory, paths, ct, RenderPart);
                    else RenderPart(null);

                    IEnumerable<string> RenderPart(string? checkpoint)
                    {
                        var files = new Dictionary<string, string>();
                        var keys = new Dictionary<string, string>();
                        void Save(string key, byte[] bytes)
                        {
                            writes.Charge(bytes.Length);
                            WriteChecked(Resolve(AssetPaths.Resolve(checkpoint!, key)), bytes, ct);
                            files.Add(key, Hash(bytes));
                        }
                        foreach (var frame in range)
                        {
                            ct.ThrowIfCancellationRequested();
                            if (frame.Prior == null) outgoing = null;
                            else if (outgoing == null)
                            {
                                outgoing = previous ?? (frame.Prior.Image == null ? null : load(frame.Prior.Image));
                                if (outgoing == null) throw Invalid($"Missing wipe source for {frame.Shot.Key}.");
                            }
                            if (frame.Local == 0) previous = null;
                            var image = frame.Shot.Still != null && previous != null ? previous :
                                frame.Image == null ? null : load(frame.Image);
                            if (image == null) throw Invalid($"Missing {frame.Shot.Key} frame {frame.Local}. Review before production.");
                            if (previous != null && (previous.Width != image.Width || previous.Height != image.Height))
                                throw Invalid($"Dimensions changed in {frame.Shot.Key} at {frame.Local}.");
                            var pins = new List<string>();
                            var view = Compose(film, frame, image, overlays, outgoing, renderer, ct, pins);
                            draw.Charge(view);
                            if (avi != null) avi.Append(renderer.Encode(view, "jpeg", 90, ct));
                            else
                            {
                                var name = FrameName(frame.Frame);
                                var fingerprint = Fingerprint(view, pins, renderer);
                                fingerprints.Add(name, fingerprint);
                                var cached = fromPart == null ? reuse(name, fingerprint) :
                                    fromPart(name, fingerprint) ?? throw Invalid($"Checkpoint inputs changed for {name}. Render into a fresh directory.");
                                if (cached != null) reused++;
                                var encoded = cached ?? renderer.Encode(view, "png", 90, ct);
                                Write(stage, name, encoded);
                                if (checkpoint != null)
                                {
                                    Save(name, encoded);
                                    keys.Add(name, fingerprint);
                                }
                            }
                            previous = image;
                        }
                        if (checkpoint != null)
                        {
                            Save("index.json", JsonSerializer.SerializeToUtf8Bytes(new MasterIndex(1, revision, "frames",
                                film.Width, film.Height, film.Fps, start, range.Length, 0, files, keys), JsonSyntax.Strict));
                            expected = files["index.json"];
                        }
                        if (directory != null) receipts.Add(new { part, start, count = range.Length, expected, resumed });
                        return files.Keys;
                    }
                }
                avi?.Complete();
                if (stream != null)
                {
                    remaining -= stream.Length;
                    stream.Position = 0;
                    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    var buffer = new byte[65536];
                    int count;
                    while ((count = stream.Read(buffer)) != 0)
                    {
                        ct.ThrowIfCancellationRequested();
                        hash.AppendData(buffer, 0, count);
                    }
                    hashes.Add("movie.avi", Convert.ToHexStringLower(hash.GetHashAndReset()));
                }
            }
            if (!movie && wave != null) Write(stage, "audio.wav", wave);
            if (film.Captions is { Length: > 0 }) Write(stage, "captions.vtt", FilmText.WebVtt(plan));
            if (master)
            {
                var web = options.Profile == "web";
                Write(stage, "delivery.json", JsonSerializer.SerializeToUtf8Bytes(new
                {
                    version = 1,
                    profile = options.Profile ?? "archive",
                    source = revision,
                    film.Width,
                    film.Height,
                    film.Fps,
                    start = frames[0].Frame,
                    count = frames.Length,
                    pattern = "frame-%04d.png",
                    video = web ? "H.264 / yuv420p / BT.709 / CFR" : "PNG / RGBA8 / sRGB",
                    container = web ? "MP4" : "directory",
                    audio = wave == null ? null : "audio.wav",
                    audioFormat = wave == null ? null : web ? "AAC mono 48000" : "PCM16 mono 48000",
                    captions = hashes.ContainsKey("captions.vtt") ? "captions.vtt" : null,
                    encodingRequired = web
                }, JsonSyntax.Strict));
            }
            var index = JsonSerializer.SerializeToUtf8Bytes(new MasterIndex(1, revision, movie ? "avi" : "frames",
                film.Width, film.Height, film.Fps, frames[0].Frame, frames.Length, wave == null ? 0 : (wave.Length - 44) / 2,
                hashes, movie ? null : fingerprints, movie ? warning : null), JsonSyntax.Strict);
            if (index.Length > 524288) throw AssetManifest.Limit("master index bytes", 524288);
            Write(stage, "index.json", index);
            return hashes.Keys;
        });
        return new(new(hashes["index.json"], "", "pass", frames.Length, frames.Length, [],
            new Dictionary<string, int> { ["frames"] = frames.Length, ["files"] = hashes.Count, ["reused"] = reused }, true,
            [], [], [], [], [], 0, null, output, [.. receipts], ArtisticReview: movie ? warning : "Check the master before encoding."), null);
    }

    internal sealed class FilmBudget(string resource, long perPart, long total)
    {
        private long _part, _used;
        internal long Available => Math.Min(perPart - _part, total - _used);
        internal void Begin() => _part = 0;
        internal void Charge(long amount)
        {
            if (amount > perPart - _part) throw AssetManifest.Limit(resource + " per part", perPart);
            if (amount > total - _used) throw AssetManifest.Limit(resource, total);
            _part += amount;
            _used += amount;
        }
    }

    private sealed class FilmWork(bool master = false)
    {
        private readonly FilmBudget _budget = new("film drawing pixels", 4_000_000_000, master ? 32_000_000_000 : 4_000_000_000);
        internal void Begin() => _budget.Begin();
        internal void Charge(Presentation view)
        {
            _budget.Charge((long)view.Width * view.Height);
            foreach (var layer in view.Plates)
                _budget.Charge((long)layer.Pixels.Width * layer.Pixels.Height + (long)Math.Ceiling(layer.Width * layer.Height));
        }
    }
}
