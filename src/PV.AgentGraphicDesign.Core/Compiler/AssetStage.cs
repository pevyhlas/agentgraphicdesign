using PV.AgentGraphicDesign.Core.Assets;
using PV.AgentGraphicDesign.Core.Authoring;
using PV.AgentGraphicDesign.Core.Persistence;
using PV.AgentGraphicDesign.Core.Rendering;
using static PV.AgentGraphicDesign.Core.Compiler.DesignCompiler;

namespace PV.AgentGraphicDesign.Core.Compiler;

public sealed partial class DesignService
{
    private DesignResult StageAssets(string destination, string? baseline, string planSha256, List<Route> routes,
        IEnumerable<Dependency> dependencies, AssetPipeline.Preview preview, AssetPipelineResult result, CancellationToken ct)
    {
        var paths = preview.Paths;
        var files = new Dictionary<string, byte[]>();
        var rows = new List<object>();
        var changed = new List<string>();
        var sheetsIndex = new Dictionary<string, string>();
        long remaining = AssetPipeline.MaxOutputBytes, baselineBytes = AssetPipeline.MaxInputBytes, pixels = 33554432;
        void Add(string name, byte[] data)
        {
            if (data.Length > AssetPipeline.MaxAssetBytes || (remaining -= data.Length) < 0)
                throw AssetManifest.Limit("stage bytes including sheets and index", AssetPipeline.MaxOutputBytes);
            files.Add(name, data);
        }
        RgbaImage Decode(byte[] data)
        {
            var image = RuntimeReview.Decode(data, ct, true, Math.Min(pixels, 4096 * 2160));
            pixels -= (long)image.Width * image.Height;
            return image;
        }

        // Keep only one page of decoded images alive. Each pair gets one row, left to right.
        var plates = new List<DrawPlate>();
        var captions = new List<Caption>();
        const int pageSize = 12, cell = 160, stride = 192;
        void Flush()
        {
            if (plates.Count == 0) return;
            if (renderer is not IPresentationRenderer encoder) throw Invalid("Review sheets require presentation rendering.");
            var page = new Presentation(2 * (cell + 8) + 8, captions.Count / 2 * stride + 8,
                "#f4f4f5", [.. plates], [.. captions]);
            var sheet = encoder.Encode(page, "png", 100, ct);
            var name = $"review-{sheetsIndex.Count + 1:D3}.png";
            Add(name, sheet);
            sheetsIndex.Add(name, Hash(sheet));
            plates.Clear();
            captions.Clear();
        }
        void Draw(RgbaImage? image, int column, int row, string label)
        {
            var box = new PixelBox(8 + column * (cell + 8), 8 + row * stride, cell, cell);
            captions.Add(new(label, new(box.X, box.Y + cell, cell, 24)));
            if (image == null) return;
            var fit = ContactSheetLayout.Fit(image.Width, image.Height, box);
            plates.Add(new(image, new(0, 0, image.Width, image.Height), box,
                fit.X, fit.Y, fit.Width, fit.Height, "checker"));
        }

        for (var i = 0; i < routes.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var route = routes[i];
            var item = result.Inventory[i];
            var after = preview.Files[route.Output];
            var extension = Path.GetExtension(route.Output).ToLowerInvariant();
            var name = $"asset-{i + 1:D3}{extension}";
            Add(name, after);
            byte[]? before = null;
            if (baseline != null)
            {
                var file = Resolve(AssetPaths.Resolve(baseline, route.Runtime));
                if (Probe(file, ct, paths, required: false))
                {
                    before = AtomicDocumentFile.ReadAllBytesBounded(file, Math.Min(baselineBytes, AssetPipeline.MaxAssetBytes), ct);
                    baselineBytes -= before.Length;
                }
            }
            var status = baseline == null ? "noBaseline" : before == null ? "missing" :
                after.AsSpan().SequenceEqual(before) ? "identical" : "different";
            if (status is "different" or "missing") changed.Add(route.Runtime);
            string? sheet = null;
            int? row = null;
            RegionReview? delta = null;
            var comparison = "bytesOnly";
            if (extension == ".png" && (before == null || route.Runtime.EndsWith(".png", StringComparison.OrdinalIgnoreCase)))
            {
                var original = before == null ? null : Decode(before);
                var current = Decode(after);
                comparison = original == null ? "unavailable" : "dimensionsDiffer";
                if (original != null && original.Width == current.Width && original.Height == current.Height)
                {
                    delta = RuntimeReview.Compare(original, current, [new(0, 0, current.Width, current.Height)], 0, ct)[0];
                    comparison = "rgba";
                }
                sheet = $"review-{sheetsIndex.Count + 1:D3}.png";
                row = captions.Count / 2;
                Draw(original, 0, row.Value, $"{i + 1:D3} / {(original == null ? "unavailable" : "before")}");
                Draw(current, 1, row.Value, $"{i + 1:D3} / after");
                if (row == pageSize - 1) Flush();
            }
            rows.Add(new
            {
                route.Runtime,
                item.Output,
                item.Sources,
                file = name,
                sha256 = item.GeneratedSha256,
                baselineSha256 = before == null ? null : Hash(before),
                status,
                comparison,
                delta,
                sheet,
                row
            });
        }
        Flush();
        var index = WorkflowIndex(new
        {
            version = 1,
            scope = "selection",
            planSha256,
            dependencies,
            assets = rows,
            sheets = sheetsIndex,
            result.Diagnostics
        });
        Add("index.json", index);
        PublishDelivery(destination, files, paths, ct);
        var counts = new Dictionary<string, int>
        {
            ["staged"] = rows.Count,
            ["changed"] = changed.Count,
            ["sheets"] = sheetsIndex.Count,
            ["diagnostics"] = result.Diagnostics.Count
        };
        return new(new(Hash(index), "", "pass", rows.Count, rows.Count, [], counts, true, [], [.. changed], [], [], [],
            0, null, destination, [.. rows], ArtisticReview: "Inspect sheets and index diagnostics. Selected preview only; run assets check for full drift."), null);
    }
}
