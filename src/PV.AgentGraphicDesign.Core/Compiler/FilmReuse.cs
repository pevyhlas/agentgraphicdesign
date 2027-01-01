using System.Runtime.InteropServices;
using System.Text.Json;
using PV.AgentGraphicDesign.Core.Assets;
using PV.AgentGraphicDesign.Core.Language;
using PV.AgentGraphicDesign.Core.Persistence;
using PV.AgentGraphicDesign.Core.Rendering;
using static PV.AgentGraphicDesign.Core.Compiler.DesignCompiler;

namespace PV.AgentGraphicDesign.Core.Compiler;

public sealed partial class DesignService
{
    private sealed record MasterIndex(int Version, string Source, string Mode, int Width, int Height, int Fps,
        int Start, int Count, int AudioSamples, Dictionary<string, string> Files,
        Dictionary<string, string>? Fingerprints = null, string? Warning = null);

    // Pin the renderer as well as the resolved view. Audio and captions are regenerated separately.
    private static string Fingerprint(Presentation view, IEnumerable<string> pins, IPresentationRenderer renderer)
    {
        var layers = view.Plates.Select(p => new
        {
            p.Crop,
            p.Clip,
            p.X,
            p.Y,
            p.Width,
            p.Height,
            p.Ground,
            p.Zoom,
            p.Opacity
        });
        return Hash(JsonSerializer.SerializeToUtf8Bytes(new
        {
            core = typeof(DesignService).Module.ModuleVersionId,
            renderer = renderer.GetType().AssemblyQualifiedName,
            engine = renderer.GetType().Module.ModuleVersionId,
            runtime = RuntimeInformation.RuntimeIdentifier,
            view.Width,
            view.Height,
            view.Background,
            pins,
            layers
        }, JsonSyntax.Strict));
    }

    private Func<string, string, byte[]?> ReadMaster(DesignRequest request, AssetPathPolicy paths, CancellationToken ct,
        FilmBudget? checkpoint = null, int start = 0, int count = 0, long allowance = 1L << 30)
    {
        if (request.Previous == null) return (_, _) => null;
        var root = Resolve(request.Previous);
        if (AssetPaths.Overlaps(root, Resolve(request.Output!))) throw Invalid("Use separate master directories.");
        Probe(root, ct, paths, true);
        byte[] ReadFile(string name, long limit)
        {
            var path = Resolve(AssetPaths.Resolve(root, name));
            Probe(path, ct, paths);
            var data = AtomicDocumentFile.ReadAllBytesBounded(path, Math.Min(limit, checkpoint?.Available ?? limit), ct);
            checkpoint?.Charge(data.Length);
            return data;
        }
        var bytes = ReadFile("index.json", 524288);
        if (Hash(bytes) != request.Expected) throw Invalid("Previous master index changed. Restore it or render cold.");
        var index = Read<MasterIndex>(bytes);
        if (index.Version != 1 || index.Mode != "frames" || index.Count is < 1 or > 1800 ||
            checkpoint != null && (index.Start != start || index.Count != count) ||
            index.Start < 0 || index.Start > 1800 - index.Count || index.Fingerprints?.Count != index.Count)
            throw Invalid("Use a pinned PNG master with frame fingerprints.");
        static bool Digest(string? value) => value?.Length == 64 && value.All(char.IsAsciiHexDigitLower);
        for (int i = index.Start; i < index.Start + index.Count; i++)
        {
            string key = FrameName(i);
            if (!Digest(index.Fingerprints.GetValueOrDefault(key)) || !Digest(index.Files.GetValueOrDefault(key)))
                throw Invalid($"Invalid prior master entry for {key}.");
        }
        long remaining = allowance;
        return (name, fingerprint) =>
        {
            if (index.Fingerprints.GetValueOrDefault(name) != fingerprint) return null;
            var data = ReadFile(name, Math.Min(remaining, AssetPipeline.MaxAssetBytes));
            remaining -= data.Length;
            if (Hash(data) != index.Files[name]) throw Invalid($"Previous master changed: {name}. Restore it or render cold.");
            return data;
        };
    }
}
