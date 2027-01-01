namespace PV.AgentGraphicDesign.Core.Rendering;

internal sealed record DrawPlate(RgbaImage Pixels, PixelBox Crop, PixelBox Clip, double X, double Y,
    double Width, double Height, string? Ground = null, int Zoom = 1, byte Opacity = 255);
internal sealed record Caption(string Text, PixelBox Box);
internal sealed record Presentation(int Width, int Height, string? Background, DrawPlate[] Plates, Caption[] Captions);

internal interface IPresentationRenderer
{
    RgbaImage Graphic(Language.FilmGraphic graphic, int width, int height, int local, int length, CancellationToken ct);
    byte[] Encode(Presentation plan, string format, int quality, CancellationToken ct);
}
