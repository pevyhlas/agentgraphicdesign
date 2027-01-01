namespace PV.AgentGraphicDesign.Core.Language;

internal sealed record Film(int Version, int Width, int Height, int Fps, FilmShot[] Shots,
    int[] Moments, FilmOverlay[]? Overlays = null, int Safe = 0, int Freeze = 12, int ChangePercent = 80,
    FilmCue[]? Audio = null, bool Mix = false, Dictionary<string, FilmTemplate>? Templates = null,
    FilmCaption[]? Captions = null, Dictionary<string, FilmTrack>? Tracks = null,
    Dictionary<string, FilmArtwork>? Artwork = null);
internal sealed record FilmArtwork(FilmPin? Image = null, Dictionary<string, FilmPin>? Frames = null,
    FilmGraphic? Graphic = null);
internal sealed record FilmCaption(int Start, int Length, string Text);
internal sealed record FilmPin(string File, string Sha256);
internal sealed record FilmShot(string Key, int Length, FilmPin? Still = null, Dictionary<string, FilmPin>? Frames = null,
    int? FadeIn = null, int? FadeOut = null, FilmCamera? Camera = null, FilmWipe? Wipe = null, string? Template = null);
internal sealed record FilmTemplate(FilmCamera? Camera = null, int FadeIn = 0, int FadeOut = 0);
internal sealed record FilmWipe(string Direction, int Length);
internal sealed record FilmKey<T>(int Frame, T Value) where T : class;
internal sealed record FilmCamera(MatrixRegion From, MatrixRegion To, FilmKey<MatrixRegion>[]? Via = null,
    string Curve = "linear");
internal sealed record FilmOptions(string Mode = "review", int Start = 0, int? Count = null,
    string? Checkpoints = null, Dictionary<string, string>? Resume = null, string? Profile = null,
    string? Decoded = null, int MaxError = 12, FilmView? View = null);
internal sealed record FilmView(int Width, int[] Samples, Dictionary<string, MatrixRegion>? Regions = null);
internal sealed record FilmOverlay(string Key, int Start, int Length, int X, int Y, int Width, int Height,
    FilmPin? Image = null, Dictionary<string, FilmPin>? Frames = null,
    byte Opacity = 255, FilmPosition? To = null, FilmKey<FilmPosition>[]? Via = null, string Curve = "linear",
    FilmGraphic? Graphic = null, FilmAnchor? Anchor = null, string? Use = null, string? Text = null);
internal sealed record FilmAnchor(string Shot, int X, int Y);
internal sealed record FilmGraphic(string Kind, string Color = "#FFE292", string EndColor = "#BC5821",
    string? Text = null, int Size = 56, int Outline = 2, int Bevel = 2, int Seed = 1);
internal sealed record FilmPosition(int X, int Y, byte Opacity);
internal sealed record FilmCue(string Key, int Start, FilmPin Sound, int Gain = 1000, int FadeIn = 0, int FadeOut = 0,
    string? Track = null, string? Shot = null);
internal sealed record FilmTrack(int Gain = 1000, FilmGain[]? Envelope = null);
internal sealed record FilmGain(int Frame, int Gain);
