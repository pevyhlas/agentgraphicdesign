using System.Globalization;
using PV.AgentGraphicDesign.Core.Assets;
using PV.AgentGraphicDesign.Core.Language;
using PV.AgentGraphicDesign.Core.Rendering;
using static PV.AgentGraphicDesign.Core.Compiler.DesignCompiler;

namespace PV.AgentGraphicDesign.Core.Compiler;

internal sealed record FilmFrame(int Frame, FilmShot Shot, int Local, FilmPin? Image)
{
    private static int Mix(int a, int b, int i, int length) =>
        length == 1 ? a : (a * (length - 1 - i) + b * i + (length - 1) / 2) / (length - 1);

    internal PixelBox Crop(int width, int height)
    {
        if (Shot.Camera == null) return new(0, 0, width, height);
        var (a, b) = Shot.Camera;
        bool Fits(MatrixRegion box) => box.X >= 0 && box.Y >= 0 && box.Width > 0 && box.Height > 0 &&
            box.X <= width - box.Width && box.Y <= height - box.Height;
        if (!Fits(a) || !Fits(b)) throw Invalid($"{Shot.Key}: camera must stay inside the source.");
        int Lerp(int start, int end) => Mix(start, end, Local, Shot.Length);
        var x = Lerp(a.X, b.X);
        var y = Lerp(a.Y, b.Y);
        return new(x, y, Lerp(a.X + a.Width, b.X + b.Width) - x, Lerp(a.Y + a.Height, b.Y + b.Height) - y);
    }

    internal FilmPosition Position(FilmOverlay layer)
    {
        int Lerp(int start, int end) => Mix(start, end, Frame - layer.Start, layer.Length);
        return layer.To is { } end ? new(Lerp(layer.X, end.X), Lerp(layer.Y, end.Y), (byte)Lerp(layer.Opacity, end.Opacity))
            : new(layer.X, layer.Y, layer.Opacity);
    }
}

/// <summary>Absolute times are integers. A missing sequence slot never shifts later shots.</summary>
internal sealed record FilmPlan(Film Source, FilmFrame[] Frames, HashSet<int> Moments)
{
    internal static FilmPlan Compile(Film film, FilmOptions options)
    {
        if (film.Version != 1 || film.Width is < 1 or > 1920 || film.Height is < 1 or > 1920 ||
            film.Width * film.Height > 1920 * 1080 || film.Fps is < 1 or > 60 || 48000 % film.Fps != 0 ||
            film.Shots.Length is < 1 or > 64 || film.Safe < 0 || film.Safe > (Math.Min(film.Width, film.Height) - 1) / 2 ||
            film.Freeze is < 2 or > 1800 || film.ChangePercent is < 1 or > 100)
            throw Invalid("Use film v1, HD canvas, fps 1..60 dividing 48000, 1..64 shots, safe inset, freeze 2..1800 and changePercent 1..100.");
        var frames = new List<FilmFrame>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        void Name(string key)
        {
            if (!JsonSyntax.Key().IsMatch(key) || !names.Add(key)) throw Invalid("Use unique simple film keys.");
        }
        foreach (var shot in film.Shots)
        {
            if (shot == null || shot.Length < 1 || shot.Length > 1800 - frames.Count ||
                (shot.Still == null) == (shot.Frames == null))
                throw Invalid("Use positive lengths, up to 1800 frames total and exactly one of still or frames.");
            Name(shot.Key);
            if (shot.Camera != null && shot.Length < 2) throw Invalid("Camera moves require at least two frames.");
            if (shot.FadeIn is < 0 or 1 || shot.FadeOut is < 0 or 1 || (long)shot.FadeIn + shot.FadeOut > shot.Length)
                throw Invalid($"{shot.Key}: use disjoint fades of at least two frames or zero.");
            if (shot.Frames != null)
                foreach (var (key, pin) in shot.Frames)
                {
                    if (pin == null || !int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var i) ||
                        i >= shot.Length || key != i.ToString(CultureInfo.InvariantCulture))
                        throw Invalid($"{shot.Key}: use canonical zero-based frame numbers within length.");
                }
            for (var i = 0; i < shot.Length; i++)
                frames.Add(new(frames.Count, shot, i, shot.Still ?? shot.Frames!.GetValueOrDefault(i.ToString(CultureInfo.InvariantCulture))));
        }
        if (film.Moments.Length is < 1 or > 32 || film.Moments.Any(i => i < 0 || i >= frames.Count) ||
            film.Moments.Distinct().Count() != film.Moments.Length)
            throw Invalid("Select 1..32 distinct absolute frames for the storyboard.");
        if (film.Overlays?.Length > 32) throw AssetManifest.Limit("overlays", 32);
        foreach (var overlay in film.Overlays ?? [])
        {
            if (overlay == null || overlay.Start < 0 || overlay.Length < 1 || overlay.Start > frames.Count - overlay.Length ||
                overlay.Width <= 0 || overlay.Height <= 0 || overlay.X < film.Safe || overlay.Y < film.Safe ||
                overlay.X > film.Width - film.Safe - overlay.Width || overlay.Y > film.Height - film.Safe - overlay.Height)
                throw Invalid("Keep overlay intervals within the film and rectangles inside the safe margin.");
            Name(overlay.Key);
            if (overlay.To is { } end && (overlay.Length < 2 || end.X < film.Safe || end.Y < film.Safe ||
                end.X > film.Width - film.Safe - overlay.Width || end.Y > film.Height - film.Safe - overlay.Height))
                throw Invalid($"{overlay.Key}: use at least two frames and keep motion within the safe margin.");
        }
        if (film.Audio?.Length > 32) throw AssetManifest.Limit("audio cues", 32);
        foreach (var cue in film.Audio ?? [])
        {
            if (cue == null || cue.Start < 0 || cue.Start >= frames.Count) throw Invalid("Place each audio cue within the film.");
            Name(cue.Key);
        }
        if (options.Start < 0 || options.Start >= frames.Count ||
            options.Count is <= 0 || options.Count > frames.Count - options.Start ||
            options.Mode == "review" && (options.Start != 0 || options.Count != null))
            throw Invalid("Use an in-bounds start and positive count for production only.");
        return new(film, frames.GetRange(options.Start, options.Count ?? frames.Count - options.Start).ToArray(), [.. film.Moments]);
    }
}
