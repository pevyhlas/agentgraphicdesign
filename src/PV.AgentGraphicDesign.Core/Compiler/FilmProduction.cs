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
        long remaining = MotionJpeg.Limit;
        var draw = new FilmWork();
        void Write(string stage, string name, byte[] bytes)
        {
            if ((remaining -= bytes.Length) < 0) throw AssetManifest.Limit("film bytes", MotionJpeg.Limit);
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
                foreach (var frame in frames)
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
                    var view = Compose(film, frame, image, overlays, outgoing, pins);
                    draw.Charge(view);
                    if (avi != null) avi.Append(renderer.Encode(view, "jpeg", 90, ct));
                    else
                    {
                        var name = FrameName(frame.Frame);
                        var fingerprint = Fingerprint(view, pins, renderer);
                        fingerprints.Add(name, fingerprint);
                        var cached = reuse(name, fingerprint);
                        if (cached != null) reused++;
                        Write(stage, name, cached ?? renderer.Encode(view, "png", 90, ct));
                    }
                    previous = image;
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
            var index = JsonSerializer.SerializeToUtf8Bytes(new MasterIndex(1, revision, options.Mode,
                film.Width, film.Height, film.Fps, frames[0].Frame, frames.Length, wave == null ? 0 : (wave.Length - 44) / 2,
                hashes, movie ? null : fingerprints, movie ? warning : null), JsonSyntax.Strict);
            if (index.Length > 524288) throw AssetManifest.Limit("master index bytes", 524288);
            Write(stage, "index.json", index);
            return hashes.Keys;
        });
        return new(new(hashes["index.json"], "", "pass", frames.Length, frames.Length, [],
            new Dictionary<string, int> { ["frames"] = frames.Length, ["files"] = hashes.Count, ["reused"] = reused }, true,
            [], [], [], [], [], 0, null, output, [], ArtisticReview: movie ? warning : "Check the master before encoding."), null);
    }

    private sealed class FilmWork
    {
        private long _remaining = 4_000_000_000;
        internal void Charge(Presentation view)
        {
            _remaining -= (long)view.Width * view.Height;
            foreach (var layer in view.Plates)
                _remaining -= (long)layer.Pixels.Width * layer.Pixels.Height + (long)Math.Ceiling(layer.Width * layer.Height);
            if (_remaining < 0) throw AssetManifest.Limit("film drawing pixels", 4_000_000_000);
        }
    }
}
