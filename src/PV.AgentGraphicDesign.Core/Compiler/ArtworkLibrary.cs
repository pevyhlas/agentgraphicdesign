using System.Text;
using System.Text.Json;
using PV.AgentGraphicDesign.Core.Assets;
using PV.AgentGraphicDesign.Core.Authoring;
using PV.AgentGraphicDesign.Core.Language;
using PV.AgentGraphicDesign.Core.Persistence;
using PV.AgentGraphicDesign.Core.Pixels;
using PV.AgentGraphicDesign.Core.Rendering;
using static PV.AgentGraphicDesign.Core.Compiler.DesignCompiler;

namespace PV.AgentGraphicDesign.Core.Compiler;

public sealed partial class DesignService
{
    // ':' is excluded from relative project paths and semantic keys.
    private static string PinSelector(string library, string key, string? theme) =>
        $"pin:{library}:{key}:" + (theme == null ? "default" : "theme:" + theme);

    private LinkedPng LoadPin(string dir, string key, Artwork pin, AssetPathPolicy paths,
        ref long pixels, ref long size, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(pin.Provenance) || pin.Width <= 0 || pin.Height <= 0 ||
            pin.Border < 0 || 2L * pin.Border >= Math.Min(pin.Width, pin.Height) ||
            (pixels += (long)pin.Width * pin.Height) > 8388608)
            throw Invalid($"Invalid dimensions, border or provenance for {key}.");
        var file = Resolve(AssetPaths.Resolve(dir, pin.File));
        Probe(file, ct, paths);
        if ((size += new FileInfo(file).Length) > 6291456) throw Invalid("Asset byte budget exceeded.");
        var png = LinkedPng.Load(dir, pin.File, pin.Sha256, ct, paths);
        if (png.Width != pin.Width || png.Height != pin.Height) throw Invalid($"Dimension mismatch for {key}.");
        return png;
    }

    private DesignResult Library(DesignRequest request, CancellationToken ct, AssetPathPolicy paths)
    {
        var inspect = request.Action == "inspect";
        var save = request.Action == "edit";
        var key = request.Target;
        if (!inspect && !save && request.Action != "preview" || request.Input.HasValue == inspect ||
            request.Edits != null || request.Output != null || request.Compare != null || request.Widths != null ||
            request.States != null || request.Preview && !save || request.Themes is { Length: not 1 } ||
            key == null && (!inspect || request.Themes != null))
            throw Invalid("Inspect design.assets.json, then preview or edit one target with expected and input. See guide project.");
        if (request.Themes != null) Simple(request.Themes[0]);
        var theme = request.Themes?[0];
        var path = Resolve(request.Source);
        var dir = Path.GetDirectoryName(path)!;
        byte[] ReadLibrary()
        {
            Probe(Resolve(path), ct, paths);
            return AtomicDocumentFile.ReadAllBytesBounded(path, JsonSyntax.LibraryLimit, ct);
        }
        var bytes = ReadLibrary();
        var revision = Hash(bytes);
        if ((!inspect || request.Expected != null) && request.Expected != revision)
            throw new DocumentEngineException("STALE_DESIGN", "Inspect the current library before editing.");
        var entries = JsonSyntax.ParseLibrary(bytes);
        if (key != null && (!entries.TryGetValue(key, out var item) || theme != null && !item.Themes.ContainsKey(theme)))
            throw Invalid("Unknown artwork or theme slot. Inspect the library for exact names.");

        if (inspect)
        {
            var rows = entries.Where(p => key == null || p.Key == key).OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => (object)new
                {
                    key = p.Key,
                    theme,
                    themes = p.Value.Themes.Keys.Order(StringComparer.Ordinal).ToArray(),
                    pin = theme == null ? p.Value.Default : p.Value.Themes[theme],
                    mediaVerified = false
                }).ToArray();
            return new(new(revision, "", "pass", rows.Length, rows.Length, [], new Dictionary<string, int>(),
                false, [], [], [], [], [], 0, null, null, rows), null);
        }

        var raw = request.Input!.Value.GetRawText();
        if (Encoding.UTF8.GetByteCount(raw) > JsonSyntax.LibraryLimit) throw Invalid("Pin exceeds 64 KiB.");
        var pin = Read<Artwork>(Encoding.UTF8.GetBytes(raw));
        var updated = JsonSyntax.ReplacePin(bytes, key!, theme, pin);
        var parsed = JsonSyntax.ParseLibrary(updated)[key!];
        if ((theme == null ? parsed.Default : parsed.Themes[theme]) != pin) throw Invalid("Pin replacement mismatch.");

        LinkedPng Verify()
        {
            long pixels = 0, size = 0;
            return LoadPin(dir, key!, pin, paths, ref pixels, ref size, ct);
        }
        var image = Verify();
        var cell = RuntimeReview.Extract(image.CopyPixels(), [new PixelRect(0, 0, pin.Width, pin.Height)], pin.Border, ct: ct).Single();
        if (cell.BorderViolations != 0 || cell.VisiblePixels == 0) throw Invalid("Expected visible art and a clear border.");
        byte[]? thumbnail = null;
        if (!save || request.Preview)
        {
            if (renderer is not IPresentationRenderer encoder) throw Invalid("Artwork preview needs a presentation renderer.");
            var scale = Math.Min(1, 512d / Math.Max(pin.Width, pin.Height));
            var crop = new PixelBox(0, 0, pin.Width, pin.Height);
            var box = new PixelBox(0, 0, Math.Max(1, (int)(pin.Width * scale)), Math.Max(1, (int)(pin.Height * scale)));
            var plate = new DrawPlate(image.CopyPixels(), crop, box, 0, 0, box.Width, box.Height);
            thumbnail = encoder.Encode(new(box.Width, box.Height, null, [plate], []), "png", 100, ct);
        }
        var proposedRevision = Hash(updated);
        if (save)
        {
            var lockPath = Resolve(path + ".lock");
            var exists = Probe(lockPath, ct, paths, required: false);
            paths.CheckReplacement(path, !exists, ct);
            using var guard = AtomicDocumentFile.AcquireExclusiveLock(lockPath, ct);
            paths.Invalidate();
            if (!ReadLibrary().AsSpan().SequenceEqual(bytes))
                throw new DocumentEngineException("STALE_DESIGN", "Artwork changed during evaluation.");
            Probe(lockPath, ct, paths);
            paths.CheckReplacement(path, false, ct);
            Verify();
            AtomicDocumentFile.WriteAtomic(path, Encoding.UTF8.GetString(updated), true, ct);
        }
        return new(new(save ? proposedRevision : revision, "", "pass", 1, 1, [], new Dictionary<string, int>(),
            save, [], [key!], [], [], [], 0, null, null, [new { key, theme, pin, mediaVerified = true, proposedRevision }]), thumbnail);
    }
}
