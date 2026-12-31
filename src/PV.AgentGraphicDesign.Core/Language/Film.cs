namespace PV.AgentGraphicDesign.Core.Language;

internal sealed record Film(int Version, int Width, int Height, int Fps, FilmShot[] Shots,
    int[] Moments, FilmOverlay[]? Overlays = null, int Safe = 0, int Freeze = 12, int ChangePercent = 80,
    FilmCue[]? Audio = null);
internal sealed record FilmPin(string File, string Sha256);
internal sealed record FilmShot(string Key, int Length, FilmPin? Still = null, Dictionary<string, FilmPin>? Frames = null,
    int FadeIn = 0, int FadeOut = 0, FilmCamera? Camera = null, FilmWipe? Wipe = null);
internal sealed record FilmWipe(string Direction, int Length);
internal sealed record FilmKey<T>(int Frame, T Value) where T : class;
internal sealed record FilmCamera(MatrixRegion From, MatrixRegion To, FilmKey<MatrixRegion>[]? Via = null,
    string Curve = "linear");
internal sealed record FilmOptions(string Mode = "review", int Start = 0, int? Count = null);
internal sealed record FilmOverlay(string Key, FilmPin Image, int Start, int Length, int X, int Y, int Width, int Height,
    byte Opacity = 255, FilmPosition? To = null, FilmKey<FilmPosition>[]? Via = null, string Curve = "linear");
internal sealed record FilmPosition(int X, int Y, byte Opacity);
internal sealed record FilmCue(string Key, int Start, FilmPin Sound);
