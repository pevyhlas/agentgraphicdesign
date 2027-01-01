using System.Globalization;
using System.Text;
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
    private sealed record FrameCheck(int Frame, string Shot, int Local, string Time, string Status, int? ChangedPixels,
        int? MissingPriorFrame);

    private DesignResult FilmReview(DesignRequest request, CancellationToken ct)
    {
        if (!request.Source.EndsWith(".film.json", StringComparison.Ordinal) || request.Target != null ||
            request.Edits != null || (request.Previous == null) != (request.Expected == null) ||
            request.Preview || request.Compare != null || request.Widths != null || request.Themes != null || request.States != null ||
            renderer is not IPresentationRenderer presentation)
            throw Invalid("Use film FILE.film.json with optional -o NEW. See guide film.");
        var paths = new AssetPathPolicy();
        var source = Resolve(request.Source);
        Probe(source, ct, paths);
        var root = Path.GetDirectoryName(source)!;
        var bytes = AtomicDocumentFile.ReadAllBytesBounded(source, 524288, ct);
        var options = request.Input?.Deserialize<FilmOptions>(JsonSyntax.Strict) ?? new();
        if (options.Mode is not ("frames" or "master" or "avi" or "review" or "assess") ||
            request.Previous != null && options.Mode is not ("frames" or "master" or "assess") ||
            options.Mode != "master" && (options.Checkpoints != null || options.Resume != null || options.Profile != null) ||
            options.Mode != "assess" && (options.Decoded != null || options.MaxError != 12 || options.View != null) ||
            options.Mode != "review" && request.Output == null)
            throw Invalid("Use review, avi, frames, master or assess. Supply a new output directory for production or assessment.");
        var plan = FilmPlan.Compile(Read<Film>(bytes), options);
        var film = plan.Source;
        if (options.Mode == "assess") return AssessFilm(plan, options, request, Hash(bytes), paths, presentation, ct);
        if (options.Profile is not (null or "archive" or "web") ||
            options.Profile == "web" && (film.Width % 2 != 0 || film.Height % 2 != 0))
            throw Invalid("Choose archive or web (even dimensions).");
        var destination = request.Output == null ? null : Resolve(request.Output);
        var checkpoints = options.Checkpoints == null ? null : Resolve(options.Checkpoints);
        if (checkpoints != null)
        {
            Probe(checkpoints, ct, paths, true);
            if (AssetPaths.Overlaps(checkpoints, destination!) || AssetPaths.Overlaps(checkpoints, source) ||
                request.Previous != null && AssetPaths.Overlaps(checkpoints, Resolve(request.Previous)))
                throw Invalid("Use a separate checkpoint directory.");
        }
        long remaining = 1L << 30, pixels = 1_200_000_000;
        string Local(FilmPin pin, string extension)
        {
            if (!pin.File.EndsWith(extension, StringComparison.Ordinal) || pin.File.Split('/').Any(s => s is "" or ".") ||
                pin.Sha256.Length != 64 || !pin.Sha256.All(char.IsAsciiHexDigitLower))
                throw Invalid($"Use relative {extension} paths and lowercase SHA-256 pins.");
            var file = Resolve(AssetPaths.Resolve(root, pin.File));
            if (destination != null && AssetPaths.Overlaps(destination, file)) throw Invalid("Separate film output from inputs.");
            if (checkpoints != null && AssetPaths.Overlaps(checkpoints, file)) throw Invalid("Separate checkpoints from inputs.");
            return file;
        }
        foreach (var shot in film.Shots)
        {
            if (shot.Still != null) Local(shot.Still, ".png");
            else foreach (var item in shot.Frames!.Values) Local(item, ".png");
        }
        byte[]? Load(FilmPin pin, string extension)
        {
            var file = Local(pin, extension);
            if (!Probe(file, ct, paths, required: false)) return null;
            var data = AtomicDocumentFile.ReadAllBytesBounded(file, Math.Min(remaining, AssetPipeline.MaxAssetBytes), ct);
            remaining -= data.Length;
            if (Hash(data) != pin.Sha256) throw Invalid($"Film pin changed: {pin.File}. Check the source.");
            return data;
        }
        RgbaImage? Image(FilmPin pin, ref long budget)
        {
            var data = Load(pin, ".png");
            if (data == null) return null;
            var image = RuntimeReview.Decode(data, ct, false, budget, maxSide: 4096);
            budget -= (long)image.Width * image.Height;
            return image;
        }
        var wave = FilmSound.Track(plan, pin => Load(pin, ".wav"), ct);
        long overlayPixels = 16_777_216;
        var overlays = new Dictionary<FilmOverlay, RgbaImage[]>();
        foreach (var overlay in film.Overlays ?? [])
        {
            if (overlay.Graphic is { } graphic)
            {
                var area = (long)overlay.Width * overlay.Height;
                if ((overlayPixels -= area) < 0) throw AssetManifest.Limit("overlay pixels", 16_777_216);
                overlays.Add(overlay, graphic.Kind == "title" ?
                    [presentation.Graphic(graphic, overlay.Width, overlay.Height, 0, overlay.Length, ct)] : []);
                continue;
            }
            var images = new RgbaImage[overlay.Frames?.Count ?? 1];
            for (var i = 0; i < images.Length; i++)
            {
                var pin = overlay.Image ?? overlay.Frames![i.ToString(CultureInfo.InvariantCulture)];
                images[i] = Image(pin, ref overlayPixels) ?? throw Invalid($"Missing overlay {overlay.Key} at {i}.");
                if (images[i].Width != images[0].Width || images[i].Height != images[0].Height)
                    throw Invalid($"Dimensions changed in overlay {overlay.Key} at {i}.");
            }
            overlays.Add(overlay, images);
        }

        if (options.Mode != "review")
            return ProduceFilm(plan, options, request.Output!, pin => Image(pin, ref pixels), overlays, wave, presentation,
                Hash(bytes), ReadMaster(request, paths, ct), paths, ct);

        var files = new Dictionary<string, byte[]>();
        var rows = new List<FrameCheck>();
        var board = new List<DrawPlate>();
        var labels = new List<Caption>();
        var columns = Math.Min(4, film.Moments.Length);
        RgbaImage? previous = null, outgoing = null;
        (int Width, int Height)? size = null;
        int run = 0;
        var draw = new FilmWork();
        foreach (var exposure in plan.Frames)
        {
            ct.ThrowIfCancellationRequested();
            if (exposure.Local == 0) { outgoing = previous; previous = null; size = null; run = 0; }
            if (exposure.Prior == null) outgoing = null;
            var still = exposure.Shot.Still != null;
            var image = still && exposure.Local > 0 ? previous : exposure.Image == null ? null : Image(exposure.Image, ref pixels);
            var status = image == null ? "missing" : still ? "hold" : "frame";
            int? changed = null;
            if (image != null)
            {
                size ??= (image.Width, image.Height);
                exposure.Crop(image.Width, image.Height);
                ValidateAnchors(film, exposure.Frame, image);
                if (size != (image.Width, image.Height)) throw Invalid($"Dimensions changed in {exposure.Shot.Key} at {exposure.Local}.");
                if (!still && previous != null)
                {
                    changed = CountChanges(previous, image, ct);
                    run = changed == 0 ? run + 1 : 1;
                    if (changed == 0) status = run >= film.Freeze ? "freeze" : "duplicate";
                    else if (changed * 100L >= film.ChangePercent * (long)image.Width * image.Height) status = "abrupt";
                }
                else run = 1;
            }
            previous = image;
            var missingPrior = outgoing == null ? exposure.Prior?.Frame : null;
            var time = FormattableString.Invariant($"{exposure.Frame}/{film.Fps}");
            rows.Add(new(exposure.Frame, exposure.Shot.Key, exposure.Local, time, status, changed, missingPrior));
            if (destination == null || !plan.Moments.Contains(exposure.Frame)) continue;
            var x = labels.Count % columns * 328 + 4;
            var y = labels.Count / columns * 212 + 4;
            var label = missingPrior is int prior
                ? FormattableString.Invariant($"#{exposure.Frame}  {status}  wipe needs #{prior}")
                : FormattableString.Invariant($"#{exposure.Frame}  {time}s  {exposure.Shot.Key}  {status}");
            labels.Add(new(label, new(x, y + 180, 320, 24)));
            if (missingPrior != null || image == null) continue;
            var scale = Math.Min(320d / film.Width, 180d / film.Height);
            var w = Math.Max(1, (int)Math.Round(film.Width * scale));
            var h = Math.Max(1, (int)Math.Round(film.Height * scale));
            var view = Compose(film, exposure, image, overlays, outgoing, presentation, draw, w, h, ct);
            var thumb = new Presentation(w, h, "#000000", [.. view.Plates.Select(p => p with
            {
                Clip = new(p.Clip.X * w / film.Width, 0, (p.Clip.X + p.Clip.Width) * w / film.Width - p.Clip.X * w / film.Width, h),
                X = p.X * w / film.Width, Y = p.Y * h / film.Height,
                Width = p.Width * w / film.Width, Height = p.Height * h / film.Height
            })], []);
            var png = presentation.Encode(thumb, "png", 100, ct);
            var small = RuntimeReview.DecodeCapture(png, ct);
            board.Add(new(small, new(0, 0, w, h), new(x, y, 320, 180), x + (320 - w) / 2, y + (180 - h) / 2, w, h));
            files.Add(FrameName(exposure.Frame), png);
        }
        if (destination != null)
        {
            files.Add("board.png", presentation.Encode(new(columns * 328, (labels.Count + columns - 1) / columns * 212,
                "#ffffff", [.. board], [.. labels]), "png", 100, ct));
            files.Add("index.html", Storyboard(rows));
        }
        var counts = rows.GroupBy(r => r.Status).ToDictionary(g => g.Key, g => g.Count());
        var missing = counts.GetValueOrDefault("missing");
        var verdict = missing == 0 ? "pass" : "incomplete";
        var index = JsonSerializer.SerializeToUtf8Bytes(new
        {
            version = 1,
            source = Hash(bytes),
            film.Fps,
            film.Width,
            film.Height,
            verdict,
            counts,
            frames = rows,
            artworkUses = film.Artwork == null ? null : film.Overlays!.Where(o => o.Use != null)
                .Select(o => new { o.Use, o.Key, o.Start, o.Length }),
            film.Captions,
            cues = film.Audio?.Select(c => new { c.Key, c.Start, sample = c.Start * (48000 / film.Fps) }),
            files = files.ToDictionary(f => f.Key, f => Hash(f.Value))
        }, JsonSyntax.Strict);
        files.Add("index.json", index);
        if (destination != null) PublishDelivery(destination, files, paths, ct);
        return new(new(Hash(index), "", verdict, rows.Count - missing, rows.Count,
            missing == 0 ? [] : [new("film", "film.missing", "all frames", $"{missing} missing", "shots", true)],
            counts, destination != null, [], [], [], [], [], 0, null, request.Output,
            [.. rows.Where(r => r.MissingPriorFrame != null || r.Status is "missing" or "freeze" or "duplicate" or "abrupt")
                .OrderBy(r => r.Status != "missing").ThenBy(r => r.MissingPriorFrame == null).Take(32)],
            ArtisticReview: "Inspect the storyboard. Consecutive source changes are advisory; restore missing frames before export."), null);
    }

    private static string FrameName(int frame) => "frame-" + frame.ToString("D4", CultureInfo.InvariantCulture) + ".png";

    private static int CountChanges(RgbaImage a, RgbaImage b, CancellationToken ct)
    {
        var left = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(a.Pixels.Span);
        var right = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(b.Pixels.Span);
        int count = 0;
        for (int i = 0; i < left.Length; i++)
        {
            if (i % 65536 == 0) ct.ThrowIfCancellationRequested();
            if (left[i] != right[i]) count++;
        }
        return count;
    }

    private static DrawPlate BasePlate(Film film, FilmFrame exposure, RgbaImage image, PixelBox clip)
    {
        var crop = exposure.Crop(image.Width, image.Height);
        double scale = Math.Min((double)film.Width / crop.Width, (double)film.Height / crop.Height);
        double w = crop.Width * scale, h = crop.Height * scale;
        var shot = exposure.Shot;
        var opacity = 255;
        if (shot.FadeIn is int fadeIn && exposure.Local < fadeIn) opacity = 255 * exposure.Local / (fadeIn - 1);
        int left = shot.Length - 1 - exposure.Local;
        if (shot.FadeOut is int fadeOut && left < fadeOut) opacity = 255 * left / (fadeOut - 1);
        return new(image, crop, clip, (film.Width - w) / 2, (film.Height - h) / 2, w, h, Opacity: (byte)opacity);
    }

    private static void ValidateAnchors(Film film, int frame, RgbaImage image)
    {
        foreach (var overlay in film.Overlays ?? [])
            if (overlay.Anchor is { } anchor && frame >= overlay.Start && frame < overlay.Start + overlay.Length &&
                (anchor.X >= image.Width || anchor.Y >= image.Height))
                throw Invalid($"{overlay.Key}: anchor outside source.");
    }

    private static Presentation Compose(Film film, FilmFrame exposure, RgbaImage image,
        Dictionary<FilmOverlay, RgbaImage[]> overlays, RgbaImage? outgoing, IPresentationRenderer backend,
        FilmWork draw, int width, int height, CancellationToken ct, List<string>? pins = null)
    {
        var canvas = new PixelBox(0, 0, film.Width, film.Height);
        var plates = new List<DrawPlate>();
        if (exposure.Prior is { } prior)
        {
            var wipe = exposure.Shot.Wipe!;
            var reveal = film.Width * exposure.Local / (wipe.Length - 1);
            var right = wipe.Direction == "right";
            plates.Add(BasePlate(film, prior, outgoing!, new(right ? reveal : 0, 0, film.Width - reveal, film.Height)));
            pins?.Add(prior.Image!.Sha256);
            plates.Add(BasePlate(film, exposure, image, new(right ? 0 : film.Width - reveal, 0, reveal, film.Height)));
        }
        else plates.Add(BasePlate(film, exposure, image, canvas));
        pins?.Add(exposure.Image!.Sha256);
        var basis = plates[^1];
        // All sequence images have equal dimensions. Reserve the entire exposure,
        // including generated sources, before asking the backend for any effect.
        bool Active(FilmOverlay layer) => exposure.Frame >= layer.Start && exposure.Frame < layer.Start + layer.Length;
        long Layer(int w, int h, double targetWidth, double targetHeight) =>
            (long)w * h + (long)Math.Ceiling(targetWidth * width / film.Width * (targetHeight * height / film.Height));
        long work = (long)width * height;
        foreach (var plate in plates)
            work += Layer(plate.Pixels.Width, plate.Pixels.Height, plate.Width, plate.Height);
        foreach (var (overlay, images) in overlays)
            if (Active(overlay))
                work += Layer(images.Length == 0 ? overlay.Width : images[0].Width,
                    images.Length == 0 ? overlay.Height : images[0].Height, overlay.Width, overlay.Height);
        draw.Charge(work);
        foreach (var (overlay, images) in overlays)
            if (Active(overlay))
            {
                var position = exposure.Position(overlay);
                var local = exposure.Frame - overlay.Start;
                var layer = images.Length == 0 ? backend.Graphic(overlay.Graphic!, overlay.Width, overlay.Height, local, overlay.Length, ct)
                    : images[overlay.Frames == null ? 0 : local];
                pins?.Add(overlay.Graphic != null ? Hash(layer.Pixels.ToArray()) :
                    (overlay.Image ?? overlay.Frames![local.ToString(CultureInfo.InvariantCulture)]).Sha256);
                double x = position.X, y = position.Y;
                if (overlay.Anchor is { } anchor)
                {
                    x = basis.X + (anchor.X - basis.Crop.X) * basis.Width / basis.Crop.Width - overlay.Width * .5 + position.X - overlay.X;
                    y = basis.Y + (anchor.Y - basis.Crop.Y) * basis.Height / basis.Crop.Height - overlay.Height * .5 + position.Y - overlay.Y;
                }
                plates.Add(new(layer, new(0, 0, layer.Width, layer.Height), canvas,
                    x, y, overlay.Width, overlay.Height, Opacity: position.Opacity));
            }
        return new(film.Width, film.Height, "#000000", [.. plates], []);
    }

    private static byte[] Storyboard(List<FrameCheck> rows)
    {
        var html = new StringBuilder("""
            <!doctype html><meta charset=utf-8><meta name=viewport content="width=device-width, initial-scale=1">
            <title>Film review</title><style>body{background:#12161c;color:#eee;font:16px system-ui;margin:4% auto;width:92%;max-width:1320px}
            img{width:100%}td,th{text-align:left;padding:.45em;border-bottom:1px solid #444}table{border-collapse:collapse;width:100%;overflow-wrap:anywhere}
            .missing,.abrupt,.freeze{color:#ffba76}section{overflow:auto}</style>
            <h1>Film review</h1><a href="board.png"><img alt="Selected frames in time order" src="board.png"></a>
            <p>Restore missing frames. Inspect repeated frames and large changes against the intended action.</p>
            <section><table><tr><th>Frame<th>Seconds<th>Shot<th>Local<th>Source<th>Changed pixels</tr>
            """);
        foreach (var row in rows)
        {
            var note = row.MissingPriorFrame is int prior ? FormattableString.Invariant($" (wipe needs #{prior})") : "";
            html.Append(FormattableString.Invariant($"<tr class={row.Status}><td>{row.Frame}<td>{row.Time}<td>{System.Net.WebUtility.HtmlEncode(row.Shot)}<td>{row.Local}<td>{row.Status}{note}<td>{row.ChangedPixels}</tr>"));
        }
        return Encoding.UTF8.GetBytes(html.Append("</table></section>").ToString());
    }
}
