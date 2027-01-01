using PV.AgentGraphicDesign.Core;
using PV.AgentGraphicDesign.Core.Language;
using PV.AgentGraphicDesign.Core.Rendering;
using PV.AgentGraphicDesign.Skia.TextShaping;
using SkiaSharp;

namespace PV.AgentGraphicDesign.Skia;

public sealed partial class SkiaRenderer
{
    RgbaImage IPresentationRenderer.Graphic(FilmGraphic graphic, int width, int height, int local, int length, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var surface = Surface(width, height);
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        float t = (float)local / Math.Max(1, length - 1);
        float x = width / 2f, y = height / 2f;
        var color = SKColor.Parse(graphic.Color);
        var clear = color.WithAlpha(0);
        using var paint = new SKPaint { Color = color, IsAntialias = true };
        switch (graphic.Kind)
        {
            case "title":
                DrawTitle(canvas, graphic, width, height, paint, ct);
                break;
            case "ring":
                paint.Style = SKPaintStyle.Stroke;
                paint.StrokeWidth = Math.Max(1, Math.Min(x, y) * .065f);
                canvas.DrawCircle(x, y, Math.Min(x, y) * (.58f + .34f * t), paint);
                break;
            case "glow":
                canvas.Scale(x, y);
                using (var glow = SKShader.CreateRadialGradient(new(1, 1), 1, [color, clear], SKShaderTileMode.Clamp))
                {
                    paint.Shader = glow;
                    canvas.DrawRect(0, 0, 2, 2, paint);
                }
                break;
            case "sweep":
                float center = width * (length == 1 ? .5f : t);
                using (var beam = SKShader.CreateLinearGradient(new(center - x * .3f, y), new(center + x * .3f, y + x * .12f),
                    [clear, color, clear], SKShaderTileMode.Clamp))
                {
                    paint.Shader = beam;
                    canvas.DrawRect(0, 0, width, height, paint);
                }
                break;
            case "particles":
                uint state = unchecked((uint)graphic.Seed);
                float Unit() => (state = unchecked(state * 1664525u + 1013904223u)) / 4294967296f;
                for (int i = 0; i < 80; i++)
                {
                    float u = Unit(), v = (Unit() + t * (.1f + Unit() * .8f)) % 1;
                    paint.Color = color.WithAlpha((byte)(Math.Min(v, 1 - v) * 460));
                    canvas.DrawCircle(u * width, (1 - v) * height, .5f + Unit() * Math.Min(x, y) * .012f, paint);
                }
                break;
        }
        using var image = surface.Snapshot();
        return new(width, height, ReadUnpremultiplied(image));
    }

    private static void DrawTitle(SKCanvas canvas, FilmGraphic graphic, int width, int height, SKPaint paint, CancellationToken ct)
    {
        using var shaping = new TextShapingService(new FontResolutionOptions { SystemFonts = false });
        var options = new TextShapingOptions { FontSize = graphic.Size, FontWeight = 700 };
        var run = shaping.ShapeText(graphic.Text!, options, ct);
        int pad = graphic.Outline + graphic.Bevel;
        float x = (width - run.TotalWidth) / 2f, y = (height - run.Height) / 2f;
        // The centered advance can fit while a glyph extends past its origin.
        if (x < pad || y < pad || shaping.Ink(run, options, ct) is not { MissingGlyph: false } ink ||
            x + ink.Left < pad || y + ink.Top < pad || x + ink.Right > width - pad || y + ink.Bottom > height - pad)
            throw new DocumentEngineException(EngineErrors.InvalidProperty, "Title does not fit. Increase the box or reduce size.");
        canvas.Translate(x, y);
        void Draw() => shaping.DrawShapedText(canvas, run, options, paint, ct);
        if (graphic.Outline > 0)
        {
            paint.Style = SKPaintStyle.StrokeAndFill;
            paint.StrokeJoin = SKStrokeJoin.Round;
            paint.StrokeWidth = 2 * graphic.Outline;
            paint.Color = SKColors.Black;
            Draw();
            paint.Style = SKPaintStyle.Fill;
        }
        if (graphic.Bevel > 0)
        {
            paint.Color = SKColors.White;
            canvas.Translate(0, -graphic.Bevel);
            Draw();
            canvas.Translate(0, 2 * graphic.Bevel);
            paint.Color = SKColor.Parse(graphic.EndColor);
            Draw();
            canvas.Translate(0, -graphic.Bevel);
        }
        using var gradient = SKShader.CreateLinearGradient(new(0, 0), new(0, run.Height),
            [SKColor.Parse(graphic.Color), SKColor.Parse(graphic.EndColor)], SKShaderTileMode.Clamp);
        paint.Shader = gradient;
        Draw();
    }
}
