using PV.AgentGraphicDesign.Core.Documents;
using PV.AgentGraphicDesign.Core.Layout;
using PV.AgentGraphicDesign.Core.Rendering;
using PV.AgentGraphicDesign.Skia.TextShaping;
using SkiaSharp;

namespace PV.AgentGraphicDesign.Skia;

internal sealed class SkiaRenderSession : ISheetSession
{
    private readonly FontDirectoryCatalog _catalog;
    private readonly Action? _onRender;
    private bool _disposed;

    internal SkiaRenderSession(InspectedFontSet fonts, CancellationToken cancellationToken,
        Func<string, SKTypeface?>? loadTypeface = null, Action? onRender = null)
    {
        _catalog = FontDirectoryCatalog.FromInspected(fonts, cancellationToken, loadTypeface);
        _onRender = onRender;
    }

    public RenderResult Render(Document document, RenderOptions options, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(options.FontDirectories);
        if (options.FontDirectories.Count != 0)
            throw new ArgumentException("Session renders cannot supply FontDirectories", nameof(options));
        _onRender?.Invoke();
        return SkiaRenderer.RenderCore(document, options, cancellationToken, _catalog);
    }

    public ITextMeasurer CreateMeasurer(FontPolicy policy)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return new SkiaTextMeasurer(policy, _catalog);
    }

    public MatrixResult Matrix(MatrixSheet plan, SheetViews views, ContactSheetOptions options, CancellationToken ct) =>
        SkiaContactSheetRenderer.RenderMatrix(plan, views.Prepare, this, options.SystemFonts, options.StrictFonts, ct, views.Order);

    public ContactSheetResult Grid(ContactSheetLayout layout, SheetViews views, ContactSheetOptions options, CancellationToken ct) =>
        SkiaContactSheetRenderer.RenderGrid(layout, views, this, options, _catalog, ct);

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _catalog.Dispose();
    }
}
