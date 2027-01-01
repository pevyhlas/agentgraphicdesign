using System.Globalization;
using PV.AgentGraphicDesign.Core.Assets;
using PV.AgentGraphicDesign.Core.Language;
using PV.AgentGraphicDesign.Core.Rendering;
using static PV.AgentGraphicDesign.Core.Compiler.DesignCompiler;

namespace PV.AgentGraphicDesign.Core.Compiler;

internal sealed record FilmFrame(int Frame, FilmShot Shot, int Local, FilmPin? Image, FilmFrame? Prior = null)
{
    private static (T A, T B, Func<int, int, int> Mix) Segment<T>(
        T from, T to, FilmKey<T>[]? via, string curve, int local, int length) where T : class
    {
        int start = 0, stop = length - 1;
        foreach (var key in via ?? [])
        {
            if (local <= key.Frame) { to = key.Value; stop = key.Frame; break; }
            from = key.Value;
            start = key.Frame;
        }
        // At most 1799^3 in the denominator; coordinates fit in 4096.
        long i = local - start, n = stop - start;
        var (p, q) = curve switch
        {
            "smoothstep" => (i * i * (3 * n - 2 * i), n * n * n),
            "easeIn" => (i * i, n * n),
            "easeOut" => (i * (2 * n - i), n * n),
            _ => (i, n)
        };
        return (from, to, (a, b) => (int)((a * (q - p) + b * p + q / 2) / q));
    }

    internal PixelBox Crop(int width, int height)
    {
        if (Shot.Camera == null) return new(0, 0, width, height);
        var camera = Shot.Camera;
        bool Fits(MatrixRegion box) => box.X >= 0 && box.Y >= 0 && box.Width > 0 && box.Height > 0 &&
            box.X <= width - box.Width && box.Y <= height - box.Height;
        if (!Fits(camera.From) || !Fits(camera.To) || camera.Via?.Any(k => !Fits(k.Value)) == true)
            throw Invalid($"{Shot.Key}: camera must stay inside the source.");
        var (a, b, Lerp) = Segment(camera.From, camera.To, camera.Via, camera.Curve, Local, Shot.Length);
        var x = Lerp(a.X, b.X);
        var y = Lerp(a.Y, b.Y);
        return new(x, y, Lerp(a.X + a.Width, b.X + b.Width) - x, Lerp(a.Y + a.Height, b.Y + b.Height) - y);
    }

    internal FilmPosition Position(FilmOverlay layer)
    {
        var first = new FilmPosition(layer.X, layer.Y, layer.Opacity);
        if (layer.To == null) return first;
        var (a, b, mix) = Segment(first, layer.To, layer.Via, layer.Curve, Frame - layer.Start, layer.Length);
        return new(mix(a.X, b.X), mix(a.Y, b.Y), (byte)mix(a.Opacity, b.Opacity));
    }
}

/// <summary>Absolute times are integers. A missing sequence slot never shifts later shots.</summary>
internal sealed record FilmPlan(Film Source, FilmFrame[] Frames, HashSet<int> Moments)
{
    private static void Keys<T>(FilmKey<T>[]? via, string curve, int length) where T : class
    {
        if (via?.Length > 16) throw AssetManifest.Limit("interior keys", 16);
        if (curve is not ("linear" or "smoothstep" or "easeIn" or "easeOut"))
            throw Invalid("Use linear, smoothstep, easeIn or easeOut.");
        int last = 0;
        foreach (var key in via ?? [])
        {
            if (key?.Value == null || key.Frame <= last || key.Frame >= length - 1)
                throw Invalid("Use strictly increasing interior local frames and a value for each key.");
            last = key.Frame;
        }
    }

    private static void CheckCamera(FilmShot shot)
    {
        if (shot.Camera is not { } camera) return;
        if (shot.Length < 2) throw Invalid("Camera moves require at least two frames.");
        long right = 0, bottom = 0;
        Keys(camera.Via, camera.Curve, shot.Length);
        foreach (var box in new[] { camera.From, camera.To }.Concat((camera.Via ?? []).Select(k => k.Value)))
        {
            if (box.X < 0 || box.Y < 0 || box.Width <= 0 || box.Height <= 0)
                throw Invalid($"{shot.Key}: use nonnegative camera origins and positive sizes.");
            right = Math.Max(right, (long)box.X + box.Width);
            bottom = Math.Max(bottom, (long)box.Y + box.Height);
        }
        // Even when all pins are missing, every key must fit one legal source.
        if (right > 4096 || bottom > 4096) throw AssetManifest.Limit("film input side", 4096);
        if (right * bottom > 4096 * 2160) throw AssetManifest.Limit("film input pixels", 4096 * 2160);
    }

    private static void CheckGraphic(string key, FilmGraphic graphic)
    {
        static bool Color(string value) => value.Length == 7 && value[0] == '#' && value.Skip(1).All(char.IsAsciiHexDigit);
        if (graphic.Kind is not ("title" or "glow" or "ring" or "sweep" or "particles") ||
            !Color(graphic.Color) || !Color(graphic.EndColor) || graphic.Size is < 8 or > 256 ||
            graphic.Outline is < 0 or > 12 || graphic.Bevel is < 0 or > 12 ||
            (graphic.Kind == "title" ? string.IsNullOrWhiteSpace(graphic.Text) || graphic.Text.Length > 120 ||
                graphic.Text.Any(c => c is < ' ' or > '~') : graphic.Text != null))
            throw Invalid($"{key}: use a title (1..120 printable ASCII characters), glow, ring, sweep or particles; #RRGGBB colors.");
    }

    private static FilmOverlay[] BindArtwork(Film film)
    {
        var artwork = film.Artwork ?? [];
        if (artwork.Count > 32) throw AssetManifest.Limit("artwork definitions", 32);
        if (film.Overlays?.Length > 32) throw AssetManifest.Limit("overlays", 32);
        foreach (var (key, source) in artwork)
        {
            if (source == null || !JsonSyntax.Key().IsMatch(key) ||
                (source.Image == null ? 0 : 1) + (source.Frames == null ? 0 : 1) + (source.Graphic == null ? 0 : 1) != 1)
                throw Invalid("Name each artwork and give it one image, sequence or graphic.");
            if (source.Graphic != null) CheckGraphic(key, source.Graphic);
        }
        var used = new HashSet<string>(StringComparer.Ordinal);
        var overlays = (film.Overlays ?? []).Select((layer, index) =>
        {
            if (layer == null) throw Invalid("Expected an overlay.");
            if (layer.Use == null)
                return layer.Text == null ? layer : throw Invalid("Set text on the inline title graphic.");
            if (!artwork.TryGetValue(layer.Use, out var source) || layer.Image != null || layer.Frames != null ||
                layer.Graphic != null || layer.Text != null && source.Graphic?.Kind != "title")
                throw Invalid($"overlays[{index}]: use one exact artwork name without inline sources. Only titles accept text.");
            used.Add(layer.Use);
            return layer with
            {
                Image = source.Image,
                Frames = source.Frames,
                Graphic = layer.Text == null ? source.Graphic : source.Graphic! with { Text = layer.Text }
            };
        }).ToArray();
        if (used.Count != artwork.Count) throw Invalid("Remove unused artwork definitions.");
        return overlays;
    }

    private static Film Bind(Film film)
    {
        var templates = film.Templates ?? [];
        if (templates.Count > 32) throw AssetManifest.Limit("film templates", 32);
        if (templates.Any(t => t.Value == null || !JsonSyntax.Key().IsMatch(t.Key)))
            throw Invalid("Use simple named templates.");
        var used = new HashSet<string>(StringComparer.Ordinal);
        var shots = film.Shots.Select((shot, index) =>
        {
            if (shot == null) throw Invalid("Expected a shot.");
            if (shot.Template is not { } name) return shot with { FadeIn = shot.FadeIn ?? 0, FadeOut = shot.FadeOut ?? 0 };
            if (!templates.TryGetValue(name, out var preset) || shot.Camera != null || shot.FadeIn != null || shot.FadeOut != null)
                throw Invalid($"shots[{index}]: use one exact template name instead of camera or fades.");
            used.Add(name);
            return shot with { Camera = preset.Camera, FadeIn = preset.FadeIn, FadeOut = preset.FadeOut };
        }).ToArray();
        if (used.Count != templates.Count) throw Invalid("Remove unused film templates.");
        return film with { Shots = shots, Overlays = BindArtwork(film) };
    }

    internal static FilmPlan Compile(Film film, FilmOptions options)
    {
        if (film.Width > 1920 || film.Height > 1920) throw AssetManifest.Limit("film output side", 1920);
        if (film.Width > 0 && film.Height > 0 && film.Width * film.Height > 1920 * 1080)
            throw AssetManifest.Limit("film output pixels", 1920 * 1080);
        if (film.Shots.Length > 64) throw AssetManifest.Limit("film shots", 64);
        if (film.Moments.Length > 32) throw AssetManifest.Limit("storyboard moments", 32);
        if (film.Version != 1 || film.Width < 1 || film.Height < 1 || film.Fps is < 1 or > 60 || 48000 % film.Fps != 0 ||
            film.Shots.Length == 0 || film.Safe < 0 || film.Safe > (Math.Min(film.Width, film.Height) - 1) / 2 ||
            film.Freeze is < 2 or > 1800 || film.ChangePercent is < 1 or > 100)
            throw Invalid("Use film v1, HD canvas, fps 1..60 dividing 48000, 1..64 shots, safe inset, freeze 2..1800 and changePercent 1..100.");
        film = Bind(film);
        var frames = new List<FilmFrame>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        void Name(string key)
        {
            if (!JsonSyntax.Key().IsMatch(key) || !names.Add(key)) throw Invalid("Use unique simple film keys.");
        }
        foreach (var shot in film.Shots)
        {
            if (shot == null || shot.Length < 1 ||
                (shot.Still == null) == (shot.Frames == null))
                throw Invalid("Use positive lengths, up to 1800 frames total and exactly one of still or frames.");
            if (shot.Length > 1800 - frames.Count) throw AssetManifest.Limit("film frames", 1800);
            Name(shot.Key);
            CheckCamera(shot);
            if (shot.FadeIn is < 0 or 1 || shot.FadeOut is < 0 or 1 || (long?)shot.FadeIn + shot.FadeOut > shot.Length)
                throw Invalid($"{shot.Key}: use disjoint fades of at least two frames or zero.");
            if (shot.Frames != null)
                foreach (var (key, pin) in shot.Frames)
                {
                    if (pin == null || !int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var i) ||
                        i >= shot.Length || key != i.ToString(CultureInfo.InvariantCulture))
                        throw Invalid($"{shot.Key}: use canonical zero-based frame numbers within length.");
                }
            FilmFrame? prior = null;
            if (shot.Wipe is { } wipe)
            {
                if (frames.Count == 0 || frames[^1].Shot.FadeOut != 0 || shot.FadeIn != 0 ||
                    wipe.Direction is not ("left" or "right") || wipe.Length < 2 || wipe.Length > shot.Length - shot.FadeOut)
                    throw Invalid($"{shot.Key}: use a left or right wipe of at least two frames between unfaded edges.");
                prior = frames[^1];
            }
            for (var i = 0; i < shot.Length; i++)
                frames.Add(new(frames.Count, shot, i, shot.Still ?? shot.Frames!.GetValueOrDefault(i.ToString(CultureInfo.InvariantCulture)),
                    i < shot.Wipe?.Length - 1 ? prior : null));
        }
        if (film.Moments.Length == 0 || film.Moments.Any(i => i < 0 || i >= frames.Count) ||
            film.Moments.Distinct().Count() != film.Moments.Length)
            throw Invalid("Select 1..32 distinct absolute frames for the storyboard.");
        int references = 0;
        foreach (var overlay in film.Overlays ?? [])
        {
            if (overlay == null || overlay.Start < 0 || overlay.Length < 1 || overlay.Start > frames.Count - overlay.Length ||
                overlay.Width <= 0 || overlay.Height <= 0 || overlay.X < film.Safe || overlay.Y < film.Safe ||
                overlay.X > film.Width - film.Safe - overlay.Width || overlay.Y > film.Height - film.Safe - overlay.Height)
                throw Invalid("Keep overlay intervals within the film and rectangles inside the safe margin.");
            Name(overlay.Key);
            if ((overlay.Image == null ? 0 : 1) + (overlay.Frames == null ? 0 : 1) + (overlay.Graphic == null ? 0 : 1) != 1)
                throw Invalid($"{overlay.Key}: use one image, graphic or a complete sequence of frames.");
            if (overlay.Anchor is { } anchor &&
                (frames[overlay.Start].Shot.Key != anchor.Shot || frames[overlay.Start + overlay.Length - 1].Shot.Key != anchor.Shot ||
                anchor.X is < 0 or >= 4096 || anchor.Y is < 0 or >= 4096))
                throw Invalid($"{overlay.Key}: anchor within one named shot and its source pixels.");
            if (overlay.Graphic != null) CheckGraphic(overlay.Key, overlay.Graphic);
            if ((references += overlay.Frames?.Count ?? 1) > 1800) throw AssetManifest.Limit("overlay images", 1800);
            if (overlay.Frames is { } sequence && (sequence.Count != overlay.Length ||
                Enumerable.Range(0, overlay.Length).Any(i => sequence.GetValueOrDefault(i.ToString(CultureInfo.InvariantCulture)) == null)))
                throw Invalid($"{overlay.Key}: use one pinned overlay frame per local number starting at zero.");
            Keys(overlay.Via, overlay.Curve, overlay.Length);
            bool Outside(FilmPosition end) => end.X < film.Safe || end.Y < film.Safe ||
                end.X > film.Width - film.Safe - overlay.Width || end.Y > film.Height - film.Safe - overlay.Height;
            if (overlay.To == null ? overlay.Via != null || overlay.Curve != "linear" :
                overlay.Length < 2 || Outside(overlay.To) || overlay.Via?.Any(k => Outside(k.Value)) == true)
                throw Invalid($"{overlay.Key}: use at least two frames and keep motion within the safe margin.");
        }
        FilmText.Validate(film.Captions, frames.Count);
        if (film.Audio?.Length > 32) throw AssetManifest.Limit("audio cues", 32);
        film = FilmSound.Bind(film, frames.Count);
        foreach (var cue in film.Audio ?? [])
        {
            if (cue == null || cue.Start < 0 || cue.Start >= frames.Count) throw Invalid("Place each audio cue within the film.");
            if (cue.Gain is < 0 or > 2000 || cue.FadeIn < 0 || cue.FadeOut < 0 ||
                !film.Mix && (cue.Gain != 1000 || cue.FadeIn != 0 || cue.FadeOut != 0))
                throw Invalid("Use mix:true for gain 0..2000 and nonnegative audio fades.");
            Name(cue.Key);
        }
        if (options.Start < 0 || options.Start >= frames.Count ||
            options.Count is <= 0 || options.Count > frames.Count - options.Start ||
            options.Mode == "review" && (options.Start != 0 || options.Count != null))
            throw Invalid("Use an in-bounds start and positive count for production only.");
        return new(film, frames.GetRange(options.Start, options.Count ?? frames.Count - options.Start).ToArray(), [.. film.Moments]);
    }
}
