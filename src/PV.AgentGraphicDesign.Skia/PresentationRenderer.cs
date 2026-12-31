using PV.AgentGraphicDesign.Core;
using PV.AgentGraphicDesign.Core.Rendering;
using PV.AgentGraphicDesign.Skia.TextShaping;
using SkiaSharp;

namespace PV.AgentGraphicDesign.Skia;

public sealed partial class SkiaRenderer
{
    private static SKSurface Surface(int w, int h) =>
        SKSurface.Create(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul))
        ?? throw new DocumentEngineException("RENDER_FAILED", "Cannot allocate presentation surface.");

    byte[] IPresentationRenderer.Encode(Presentation plan, string format, int quality, CancellationToken ct)
    {
        using var surface = Surface(plan.Width, plan.Height);
        var canvas = surface.Canvas;
        canvas.Clear(plan.Background == null ? SKColors.Transparent : SKColor.Parse(plan.Background));
        foreach (var plate in plan.Plates)
        {
            ct.ThrowIfCancellationRequested();
            var cell = plate.Clip;
            var clip = SKRect.Create(cell.X, cell.Y, cell.Width, cell.Height);
            canvas.Save();
            canvas.ClipRect(clip);
            if (plate.Ground == "checker")
            {
                using var paint = new SKPaint { Color = SKColor.Parse("#d4d4d8") };
                canvas.DrawColor(SKColors.White);
                var step = 4 * plate.Zoom;
                for (int y = 0; y < cell.Height; y += step)
                    for (int x = y / step % 2 == 0 ? step : 0; x < cell.Width; x += 2 * step)
                        canvas.DrawRect(cell.X + x, cell.Y + y, step, step, paint);
            }
            else if (plate.Ground != null) canvas.DrawColor(SKColor.Parse(plate.Ground));
            var input = plate.Pixels;
            using var raw = SKImage.FromPixelCopy(new SKImageInfo(input.Width, input.Height, SKColorType.Rgba8888,
                SKAlphaType.Unpremul), input.Pixels.Span) ?? throw new DocumentEngineException("RENDER_FAILED", "Cannot copy pixels.");
            var crop = plate.Crop;
            using var premul = Surface(crop.Width, crop.Height);
            premul.Canvas.Clear(SKColors.Transparent);
            premul.Canvas.DrawImage(raw, -crop.X, -crop.Y, new SKSamplingOptions(SKFilterMode.Nearest));
            using var image = premul.Snapshot();
            var target = SKRect.Create((float)plate.X, (float)plate.Y, (float)plate.Width, (float)plate.Height);
            var sampling = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear);
            if (plate.Zoom == 1)
            {
                using var opacity = plate.Opacity == 255 ? null : new SKPaint { Color = SKColors.White.WithAlpha(plate.Opacity) };
                canvas.DrawImage(image, target, sampling, opacity);
            }
            else
            {
                using var tile = Surface((int)plate.Width / plate.Zoom, (int)plate.Height / plate.Zoom);
                tile.Canvas.Clear(SKColors.Transparent);
                tile.Canvas.DrawImage(image, SKRect.Create(tile.Canvas.DeviceClipBounds.Width, tile.Canvas.DeviceClipBounds.Height), sampling);
                using var sized = tile.Snapshot();
                canvas.DrawImage(sized, target, new SKSamplingOptions(SKFilterMode.Nearest));
            }
            canvas.Restore();
        }
        if (plan.Captions.Length > 0)
        {
            using var shaping = new TextShapingService(new FontResolutionOptions { SystemFonts = false });
            foreach (var label in plan.Captions)
                SkiaContactSheetRenderer.DrawLabel(canvas, shaping, label.Text, label.Box, SKColors.Black, ct);
        }
        ct.ThrowIfCancellationRequested();
        using var result = surface.Snapshot();
        if (format == "jpeg")
        {
            var pixels = ReadUnpremultiplied(result);
            for (int i = 3; i < pixels.Length; i += 4)
                if (pixels[i] != 255) throw new DocumentEngineException(EngineErrors.InvalidProperty, "JPEG requires an opaque result. Set background.");
        }
        var codec = format switch { "jpeg" => SKEncodedImageFormat.Jpeg, "webp" => SKEncodedImageFormat.Webp, _ => SKEncodedImageFormat.Png };
        using var encoded = result.Encode(codec, quality) ?? throw new DocumentEngineException("RENDER_FAILED", "Presentation encoding failed.");
        return encoded.ToArray();
    }
}
