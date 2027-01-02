using PV.AgentGraphicDesign.Core.Documents.Nodes;

namespace PV.AgentGraphicDesign.Core.Rendering;

internal sealed record LegibilityRequest(int[] Sizes, string[]? Backgrounds = null, Guid[]? Regions = null,
    int ReferenceSize = 512, double MinContrast = 3, double? MinPairContrast = null, bool SafeZone = false,
    bool SystemFonts = false, bool StrictFonts = false, string[]? FontDirectories = null);

internal sealed record LegibilitySettings(int[] Sizes, string[] Backgrounds, Guid[]? Regions, int ReferenceSize,
    double MinContrast, double? MinPairContrast, bool SafeZone, bool SystemFonts, bool StrictFonts)
{
    internal static LegibilitySettings Validate(LegibilityRequest request)
    {
        var grounds = request.Backgrounds ?? ["#ffffff", "#000000"];
        if (request.Sizes is { Length: > 8 } || grounds.Length > 4 || request.Regions?.Length > 32 ||
            request.FontDirectories?.Length > 16)
            throw new DocumentEngineException(EngineErrors.ResourceLimit, "Too many analysis inputs");
        if (request.ReferenceSize is < 64 or > 1024 || request.Sizes is not { Length: > 0 } ||
            request.Sizes.Any(s => s < 1 || s > request.ReferenceSize) || grounds.Length == 0 ||
            request.Regions is { } ids && (ids.Length == 0 || ids.Distinct().Count() != ids.Length) ||
            !Valid(request.MinContrast) || request.MinPairContrast is double pair && !Valid(pair))
            throw new DocumentEngineException(EngineErrors.InvalidArguments, "Invalid analysis sizes, regions or thresholds");
        return new([.. request.Sizes], grounds.Select(ReviewColor.ParseOpaque).ToArray(), request.Regions?.ToArray(),
            request.ReferenceSize, request.MinContrast, request.MinPairContrast, request.SafeZone, request.SystemFonts, request.StrictFonts);

        static bool Valid(double ratio) => ratio is >= 1 and <= 21;
    }
}

internal sealed record LegibilityStep(int Size, int Width, int Height, string Status, LegibilitySamples? Measurements);
internal sealed record LegibilityReport(string? Document, string DocumentSha256, Guid? NodeId, LegibilitySettings Settings,
    Guid[] RegionIds, LegibilityStep[] Steps, RenderDiagnostic[] Diagnostics, Guid? UnavailableImage)
{
    public string Algorithm => "agd-legibility/1";
    public string[] Checks => Settings.SafeZone ? ["contrast", "coverage", "safeZone"] : ["contrast", "coverage"];
    public bool PlacementSensitive => true;
    public string Outcome => Steps.Any(s => s.Status == "failed") ? "failed"
        : Steps.Any(s => s.Status == "incomplete") ? "incomplete"
        : Steps.Any(s => s.Status == "unsupported") ? "unsupported" : "passed";
}

internal sealed record AnalysisRegions(Guid[] Ids, Guid[] Residual, int Nodes)
{
    internal static AnalysisRegions Select(TransientDocument snapshot, Guid? nodeId, Guid[]? explicitIds, CancellationToken ct)
    {
        var index = DocumentIndex.Build(snapshot.Document);
        var root = nodeId.HasValue ? index.Find(nodeId.Value)! : snapshot.Document.Root;
        var selected = explicitIds?.ToHashSet() ?? (root.Visible && root is IContainerNode parent
            ? parent.Children.Where(n => n.Visible).Select(n => n.Id).ToHashSet() : []);
        if (selected.Count > 32)
            throw new DocumentEngineException(EngineErrors.ResourceLimit, "Analysis supports at most 32 regions");
        var regions = new List<Guid>();
        var residual = new List<Guid>();
        Visit(root, false, true);
        if (regions.Count != selected.Count)
            throw new DocumentEngineException(EngineErrors.NodeNotFound, "Region outside the selected artwork");
        return new([.. regions], [.. residual], index.Count);

        void Visit(Node node, bool inside, bool visible)
        {
            ct.ThrowIfCancellationRequested();
            if (selected.Contains(node.Id))
            {
                if (inside)
                    throw new DocumentEngineException(EngineErrors.InvalidArguments, "Analysis regions must be disjoint");
                regions.Add(node.Id);
                inside = true;
            }
            visible &= node.Visible;
            if (node is IContainerNode container)
            {
                foreach (var child in container.Children.OrderBy(n => n.Order, StringComparer.Ordinal))
                    Visit(child, inside, visible);
            }
            else if (!inside && visible)
                residual.Add(node.Id);
        }
    }
}

internal sealed record AnalysisPlan(int Size, double Scale, RasterExportDimensions Raster, long Operations)
{
    internal static AnalysisPlan[] Create(double width, double height, AnalysisRegions regions, LegibilitySettings settings)
    {
        if (settings.SafeZone && width != height)
            throw new DocumentEngineException(EngineErrors.InvalidDimensions, "Safe zone requires a square canvas");
        long r = regions.Ids.Length;
        var surfaces = 1 + r + (regions.Residual.Length > 0 ? 1 : 0);
        long pixels = 0;
        var plans = new List<AnalysisPlan>();
        foreach (var size in settings.Sizes)
        {
            var scale = size / Math.Max(width, height);
            if (!RasterExportDimensions.TryMeasure(width, height, scale, out var raster, out var error))
                throw new DocumentEngineException(EngineErrors.InvalidDimensions, error);
            if (scale > RasterExportDimensions.MaxRenderScale)
                throw new DocumentEngineException(EngineErrors.InvalidDimensions, "Analysis scale exceeds 1000");
            pixels = checked(pixels + raster.Pixels * surfaces);
            if (pixels > RgbaImage.MaxPixelCount)
                throw new DocumentEngineException(EngineErrors.ResourceLimit, "Analysis exceeds 64000000 output pixels");
            var operations = checked(3 * regions.Nodes * (surfaces + 1)
                + raster.Pixels * (surfaces + r + 3 + (settings.SafeZone ? 1 : 0))
                + settings.Backgrounds.Length * (1 + 2 * r + r * (r - 1) / 2));
            plans.Add(new(size, scale, raster, operations));
        }
        return [.. plans];
    }

    internal LegibilityStep Step(string status, LegibilitySamples? measurements = null) =>
        new(Size, Raster.Width, Raster.Height, status, measurements);
}

internal sealed class VectorLegibility(IRenderer renderer, IReferenceReader? reader = null, Action? onCopy = null)
{
    internal async Task<LegibilityReport> AnalyzeAsync(AssetReference reference, LegibilityRequest request,
        string baseDirectory, CancellationToken ct = default, long operations = AnalysisWork.MaxOperations)
    {
        ct.ThrowIfCancellationRequested();
        var settings = LegibilitySettings.Validate(request);
        var work = new AnalysisWork(operations);
        var inputs = await (reader ?? new ReferenceReader()).ReadAsync([reference], request.FontDirectories ?? [], baseDirectory, ct);
        var source = inputs.References[0].Source;
        using var session = renderer.OpenSession(inputs.Fonts, ct);
        if (session is not IAnalysisSession analysis)
            throw new DocumentEngineException(EngineErrors.RenderUnavailable, "Renderer lacks bounded analysis support");
        var policy = new FontPolicy { SystemFonts = settings.SystemFonts, StrictFonts = settings.StrictFonts };
        var engine = new DocumentEngine(measurerFactory: p => new AnalysisWork.MeteredMeasurer(analysis.CreateMeasurer(p), work));
        var builder = new TransientDocumentBuilder(engine.MeasureTransient, _ =>
        {
            onCopy?.Invoke();
            return source.Snapshot();
        });
        var snapshot = builder.Build(source.Document, reference.NodeId,
            reference.NodeId.HasValue ? TransientCrop.Ink : TransientCrop.Canvas, policy, ct);
        snapshot.SetBackground(TransientBackground.None);
        var regions = AnalysisRegions.Select(snapshot, reference.NodeId, settings.Regions, ct);
        var canvas = snapshot.Document.Canvas;
        var plans = AnalysisPlan.Create(canvas.Width, canvas.Height, regions, settings);
        var diagnostics = new List<RenderDiagnostic>();
        Collect(snapshot.Diagnostics);
        var steps = new List<LegibilityStep>();
        var available = work.Reserve(2L * regions.Nodes);
        try
        {
            foreach (var plan in plans)
            {
                ct.ThrowIfCancellationRequested();
                available = available && work.Reserve(plan.Operations);
                steps.Add(available ? Measure(plan) : plan.Step("incomplete"));
            }
        }
        catch (UnavailableImageException ex)
        {
            ct.ThrowIfCancellationRequested();
            return new(source.OutputPath, source.Sha256, reference.NodeId, settings, regions.Ids,
                plans.Select(p => p.Step("unsupported")).ToArray(), [.. diagnostics], ex.NodeId);
        }
        ct.ThrowIfCancellationRequested();
        return new(source.OutputPath, source.Sha256, reference.NodeId, settings, regions.Ids, [.. steps], [.. diagnostics], null);

        void Collect(IReadOnlyList<RenderDiagnostic> messages)
        {
            foreach (var message in messages)
            {
                if (diagnostics.Count > 64) break;
                if (diagnostics.Contains(message)) continue;
                diagnostics.Add(diagnostics.Count == 64
                    ? new(RenderDiagnosticCodes.DiagnosticsTruncated, "Further analysis diagnostics omitted")
                    : message);
            }
        }

        LegibilityStep Measure(AnalysisPlan plan)
        {
            var options = new RenderOptions
            {
                Format = RenderFormat.Rgba8,
                Scale = plan.Scale,
                SystemFonts = settings.SystemFonts,
                StrictFonts = settings.StrictFonts
            };
            RgbaImage Draw(Guid[]? ids)
            {
                snapshot.ApplyMask(ids, ct);
                var render = analysis.RenderAnalysis(snapshot.Document, options, work, ct);
                if (render.Width != plan.Raster.Width || render.Height != plan.Raster.Height)
                    throw new DocumentEngineException(EngineErrors.InvalidDimensions, "Unexpected analysis raster size");
                Collect(render.Diagnostics);
                return RgbaImage.FromRender(render);
            }
            var artwork = Draw(null);
            var masks = regions.Ids.Select(id => Draw([id])).ToArray();
            var residual = regions.Residual.Length == 0 ? null : Draw(regions.Residual);
            snapshot.ApplyMask(null, ct);
            var samples = LegibilitySamples.Measure(artwork, masks, residual, regions.Ids, settings, ct);
            return plan.Step(samples.Findings.Count > 0 ? "failed" : samples.Unsupported ? "unsupported" : "passed", samples);
        }
    }
}
