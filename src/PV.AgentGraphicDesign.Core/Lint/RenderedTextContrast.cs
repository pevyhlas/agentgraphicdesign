using PV.AgentGraphicDesign.Core.Artifacts;
using PV.AgentGraphicDesign.Core.Authoring;
using PV.AgentGraphicDesign.Core.Documents;
using PV.AgentGraphicDesign.Core.Documents.Nodes;
using PV.AgentGraphicDesign.Core.Import;
using PV.AgentGraphicDesign.Core.Rendering;
using PV.AgentGraphicDesign.Core.Serialization;

namespace PV.AgentGraphicDesign.Core.Lint;

public sealed record RenderedContrastReport(Guid TextId, string Ground, double Scale, string Status,
    double RequiredRatio, byte MinimumCoverage,
    int Samples, int BelowThreshold, double? MinimumRatio, double? MeanRatio, int? WorstX, int? WorstY,
    IReadOnlyList<RenderDiagnostic> Diagnostics)
{
    public bool Passed => Status == "measured" && BelowThreshold == 0;
}

/// <summary>Measures the effect of a text node on actual rendered sRGB pixels at one scale.</summary>
public static class RenderedTextContrast
{
    public const int MaxPixelsPerPass = 8_388_608;
    public const long MaxSourcePixels = 33_554_432;
    private const int MaxRenderPasses = 6;
    internal const long MaxExpandedImagePixels = MaxSourcePixels / (1 + MaxRenderPasses);

    public static RenderedContrastReport Assess(Document document, Guid textId, IRenderer renderer, string ground,
        double requiredRatio = 4.5, double scale = 1, byte minimumCoverage = 230,
        InspectedFontSet? fonts = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(renderer);
        cancellationToken.ThrowIfCancellationRequested();
        if (!double.IsFinite(requiredRatio) || requiredRatio is < 1 or > 21)
            throw new ArgumentOutOfRangeException(nameof(requiredRatio));
        if (!double.IsFinite(scale) || scale <= 0)
            throw new ArgumentOutOfRangeException(nameof(scale));
        if (minimumCoverage == 0)
            throw new ArgumentOutOfRangeException(nameof(minimumCoverage));
        ground = ReviewColor.ParseOpaque(ground);
        SrgbColor.TryParse(ground, out var matte);

        Document scene;
        lock (DocumentSynchronization.For(document))
        {
            DocumentSynchronization.EnsureSupportedVersion(document);
            AuthoringBounds.Check(document.Root);
            scene = DocumentSerializer.Deserialize(DocumentSerializer.Serialize(document))!;
        }
        if (!RasterExportDimensions.TryMeasure(scene.Canvas.Width, scene.Canvas.Height, scale, out var size, out var error))
            throw new DocumentEngineException(EngineErrors.ResourceLimit, error);
        if (size.Pixels > MaxPixelsPerPass)
            throw new DocumentEngineException(EngineErrors.ResourceLimit,
                $"Contrast requires a nonempty raster of at most {MaxPixelsPerPass} pixels");
        var (width, height) = size;

        var index = DocumentIndex.Build(scene);
        var node = index.Find(textId) ??
            throw new DocumentEngineException(EngineErrors.NodeNotFound, "Contrast target was not found");
        if (node is not TextNode text)
            throw new DocumentEngineException(EngineErrors.InvalidNodeType, "Contrast target must be text");
        var remaining = MaxSourcePixels;
        CheckImages(scene.Root, ref remaining, cancellationToken);

        fonts ??= InspectedFontSet.Inspect([], AppContext.BaseDirectory, false, cancellationToken);
        using var session = renderer.OpenSession(fonts, cancellationToken);
        var options = new RenderOptions { Format = RenderFormat.Rgba8, Scale = scale, SystemFonts = false };
        var diagnostics = new HashSet<RenderDiagnostic>();
        RgbaImage Render()
        {
            var result = session.Render(scene, options, cancellationToken);
            if (result.Width != width || result.Height != height)
                throw new DocumentEngineException(EngineErrors.InvalidDimensions, "Unexpected contrast raster size");
            diagnostics.UnionWith(result.Diagnostics);
            return RgbaImage.FromRender(result);
        }

        var original = Render();
        var visible = text.Visible;
        text.Visible = false;
        var background = Render();
        text.Visible = visible;

        // The original and hidden renders alone cannot distinguish invisible ink on a
        // matching background from empty space. Probe in situ so clipping and later paint
        // still mask the glyph. Preserve inherited stroke geometry on the private copy.
        var style = text.Style;
        for (var parent = index.ParentOf(textId) as Node; style is null && parent is not null;
            parent = index.ParentOf(parent.Id) as Node)
            style = parent.Style;
        text.Style = new Style
        {
            // Retain a layer when the renderer used one for local opacity.
            BlendMode = text.Style?.BlendMode ?? (text.Style is { Opacity: not 1 } ? "normal" : null),
            Fill = style is null || style.Fill is not null ? new Fill() : null,
            Stroke = style?.Stroke is { } source ? new Stroke
            {
                Width = source.Width,
                Cap = source.Cap,
                Join = source.Join,
                MiterLimit = source.MiterLimit,
                DashArray = source.DashArray,
                DashOffset = source.DashOffset
            } : null
        };
        RgbaImage Probe(string color)
        {
            if (text.Style.Fill is { } fill)
                fill.Color = color;
            if (text.Style.Stroke is { } stroke)
                stroke.Color = color;
            return Render();
        }

        var black = Probe("#000000");
        var white = Probe("#ffffff");
        var anyCoverage = false;
        var anyDifference = false;
        int samples = 0, below = 0;
        int? worstX = null, worstY = null;
        double? minimum = null;
        double sum = 0;
        for (var y = 0; y < height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var x = 0; x < width; x++)
            {
                var dark = black.Pixel(x, y);
                var light = white.Pixel(x, y);
                // Both opaque probes have equal resulting alpha. Compare premultiplied
                // channels so a faint edge over a transparent canvas stays faint.
                var delta = Math.Max(Math.Abs(light.R - dark.R),
                    Math.Max(Math.Abs(light.G - dark.G), Math.Abs(light.B - dark.B)));
                anyCoverage |= delta * light.A > 0;
                if (delta * light.A < minimumCoverage * 255)
                    continue;
                var ink = Flatten(original.Pixel(x, y));
                var behind = Flatten(background.Pixel(x, y));
                anyDifference |= ink != behind;
                var ratio = WcagContrast.Ratio(ink.Luminance, behind.Luminance);
                sum += ratio;
                samples++;
                if (ratio < requiredRatio)
                    below++;
                if (minimum is null || ratio < minimum)
                {
                    minimum = ratio;
                    worstX = x;
                    worstY = y;
                }
            }
        }
        var status = samples == 0 ? "insufficientSamples" : anyDifference ? "measured" : "indistinguishable";
        // Only attribute a missing signal to occlusion if removing later paint restores it.
        if (!anyCoverage && visible && SuppressLaterPaint(index, text))
        {
            var uncoveredBlack = Probe("#000000");
            var uncoveredWhite = Probe("#ffffff");
            for (var y = 0; y < height; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var offset = y * uncoveredBlack.Width * 4;
                var length = uncoveredBlack.Width * 4;
                if (!uncoveredBlack.Pixels.Span.Slice(offset, length)
                    .SequenceEqual(uncoveredWhite.Pixels.Span.Slice(offset, length)))
                {
                    status = "occluded";
                    break;
                }
            }
        }
        return new RenderedContrastReport(textId, ground, scale, status, requiredRatio, minimumCoverage, samples, below, minimum,
            samples == 0 ? null : sum / samples, worstX, worstY,
            diagnostics.OrderBy(d => d.Code, StringComparer.Ordinal).ThenBy(d => d.Message, StringComparer.Ordinal).ToArray());

        SrgbColor Flatten(RgbaPixel p)
        {
            var color = new SrgbColor(p.R / 255d, p.G / 255d, p.B / 255d, p.A / 255d).Over(matte);
            return new SrgbColor(ReviewColor.ToByte(color.R) / 255d, ReviewColor.ToByte(color.G) / 255d,
                ReviewColor.ToByte(color.B) / 255d, 1);
        }
    }

    private static bool SuppressLaterPaint(DocumentIndex index, Node node)
    {
        var changed = false;
        while (index.ParentOf(node.Id) is IContainerNode parent)
        {
            foreach (var sibling in parent.Children)
            {
                if (sibling.Visible && string.CompareOrdinal(sibling.Order, node.Order) > 0)
                {
                    sibling.Visible = false;
                    changed = true;
                }
            }
            node = (Node)parent;
        }
        return changed;
    }

    private static void CheckImages(Node node, ref long remaining, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!node.Visible)
            return;
        if (node is ImageNode image)
        {
            if (!SvgResourcePolicy.TryDecodeDataImage(image.Src, out var png, out var info, out _, ct))
                throw new DocumentEngineException(EngineErrors.InvalidProperty,
                    "Contrast requires valid embedded PNGs; resolve linked images before assessment");
            if (info.MimeType != "image/png")
                throw new DocumentEngineException(ArtifactDescriptorContract.ProfileUnsupported,
                    "Contrast only supports verified RGBA8 PNG images");

            // Charge source dimensions, even for a tiny destination. Every occurrence
            // may be decoded once for verification and again in each renderer pass.
            remaining -= (long)info.Width * info.Height * (1 + MaxRenderPasses);
            if (remaining < 0)
                throw new DocumentEngineException(EngineErrors.ResourceLimit,
                    $"Contrast exceeds the cumulative {MaxSourcePixels} source pixel budget");
            PngStructure.ValidateBounded(png, info.Width, info.Height, ct, null, SvgResourcePolicy.MaxDecodedImageBytes);
            PngRgbaVerifier.Verify(png, info.Width, info.Height, ct.ThrowIfCancellationRequested);
        }
        if (node is IContainerNode container)
            foreach (var child in container.Children)
                CheckImages(child, ref remaining, ct);
    }
}
