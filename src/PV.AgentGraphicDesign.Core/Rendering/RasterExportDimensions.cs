namespace PV.AgentGraphicDesign.Core.Rendering;

/// <summary>Effective viewport shared by the renderer, batch production, CLI and MCP.</summary>
internal readonly record struct RasterExportDimensions(int Width, int Height)
{
    public const int MaxDimension = RgbaImage.MaxDimension;
    public const double MaxRenderScale = 1_000;
    public long Pixels => checked((long)Width * Height);

    // Callers separately bound scale: file exports allow 0.1–4, previews and internal
    // rendering may use other positive factors.
    public static bool TryMeasure(double width, double height, double scale, out RasterExportDimensions size, out string error)
    {
        size = default;
        var scaledWidth = width * scale;
        var scaledHeight = height * scale;
        if (!double.IsFinite(scaledWidth) || !double.IsFinite(scaledHeight) ||
            scale <= 0 || scaledWidth < 0.5 || scaledHeight < 0.5)
        {
            error = FormattableString.Invariant($"Render dimensions must be positive, finite and round to at least one pixel; got {scaledWidth}x{scaledHeight}");
            return false;
        }
        if (scaledWidth > MaxDimension || scaledHeight > MaxDimension)
        {
            error = FormattableString.Invariant($"Render dimensions exceed maximum ({MaxDimension}); got {scaledWidth}x{scaledHeight}");
            return false;
        }

        var measured = new RasterExportDimensions(
            checked((int)Math.Round(scaledWidth, MidpointRounding.AwayFromZero)),
            checked((int)Math.Round(scaledHeight, MidpointRounding.AwayFromZero)));
        if (measured.Pixels > RgbaImage.MaxPixelCount)
        {
            error = $"Render pixel count exceeds maximum ({RgbaImage.MaxPixelCount}); got {measured.Pixels} ({measured.Width}x{measured.Height})";
            return false;
        }
        size = measured;
        error = string.Empty;
        return true;
    }
}
