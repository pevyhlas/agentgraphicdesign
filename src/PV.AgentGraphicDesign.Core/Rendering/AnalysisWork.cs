using PV.AgentGraphicDesign.Core.Documents;
using PV.AgentGraphicDesign.Core.Layout;

namespace PV.AgentGraphicDesign.Core.Rendering;

// Require explicit support: a renderer that falls back to placeholders cannot certify artwork.
internal interface IAnalysisSession : IRenderSession
{
    ITextMeasurer CreateMeasurer(FontPolicy policy);
    RenderResult RenderAnalysis(Document document, RenderOptions options, AnalysisWork work, CancellationToken ct);
}

internal sealed class UnavailableImageException(Guid nodeId) : Exception
{
    internal Guid NodeId { get; } = nodeId;
}

/// <summary>One call, including the crop and every mask. These are hard limits, separate from step reservations.</summary>
internal sealed class AnalysisWork
{
    internal const long MaxOperations = 1L << 32;
    internal const long MaxText = 64_000_000;
    private long _remaining;
    internal long SourcePixels { get; private set; }
    internal long TextUnits { get; private set; }

    internal AnalysisWork(long operations = MaxOperations)
    {
        if (operations is < 0 or > MaxOperations)
            throw new ArgumentOutOfRangeException(nameof(operations));
        _remaining = operations;
    }

    internal bool Reserve(long operations)
    {
        if (operations > _remaining)
            return false;
        _remaining -= operations;
        return true;
    }

    internal void ChargeText(string line)
    {
        var units = 64L + line.Length;
        if (units > MaxText - TextUnits)
            throw new DocumentEngineException(EngineErrors.ResourceLimit, "Analysis exceeds 64000000 text units");
        TextUnits += units;
    }

    internal void ChargeImage(int width, int height)
    {
        var pixels = checked((long)width * height);
        if (width <= 0 || height <= 0 || pixels > RgbaImage.MaxPixelCount - SourcePixels)
            throw new DocumentEngineException(EngineErrors.ResourceLimit, "Analysis exceeds 64000000 decoded image pixels");
        SourcePixels += pixels;
    }

    internal sealed class MeteredMeasurer(ITextMeasurer inner, AnalysisWork work) : ITextMeasurer, IDisposable
    {
        public TextMeasurement Measure(TextMeasurementRequest request, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            work.ChargeText(request.Text);
            return inner.Measure(request, cancellationToken);
        }

        public void Dispose() => (inner as IDisposable)?.Dispose();
    }
}
