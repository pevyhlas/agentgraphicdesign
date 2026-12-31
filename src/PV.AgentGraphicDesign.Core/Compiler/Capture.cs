using System.Text;
using System.Text.Json;
using PV.AgentGraphicDesign.Core.Assets;
using PV.AgentGraphicDesign.Core.Authoring;
using PV.AgentGraphicDesign.Core.Language;
using PV.AgentGraphicDesign.Core.Motion;
using PV.AgentGraphicDesign.Core.Persistence;
using PV.AgentGraphicDesign.Core.Pixels;
using PV.AgentGraphicDesign.Core.Rendering;
using static PV.AgentGraphicDesign.Core.Compiler.DesignCompiler;

namespace PV.AgentGraphicDesign.Core.Compiler;

public sealed partial class DesignService
{
    private sealed record Region(PixelRect Rect, int Allow = 0, ComponentMetrics? Design = null, ComponentMetrics? Runtime = null);
    private sealed record CaptureRules(Dictionary<string, Region> Regions, byte Tolerance = 0);

    private DesignResult Capture(DesignRequest request, CancellationToken ct)
    {
        if (request.Compare is not [string reference] || request.Output != null || request.Edits != null ||
            request.Expected != null || request.Widths != null || request.States != null || request.Themes != null)
            throw Invalid("Use capture actual.png --compare reference.png with optional input, target and preview.");
        var paths = new AssetPathPolicy();
        RgbaImage Decode(string file)
        {
            if (!file.EndsWith(".png", StringComparison.Ordinal)) throw Invalid("Expected .png captures.");
            var path = Resolve(file);
            Probe(path, ct, paths);
            return RuntimeReview.DecodeScreenshot(AtomicDocumentFile.ReadAllBytesBounded(path, 40 * 1024 * 1024, ct), ct);
        }
        var actual = Decode(request.Source);
        var expected = Decode(reference);
        var rules = new CaptureRules(new() { ["screen"] = new(new(0, 0, actual.Width, actual.Height)) });
        if (request.Input is { } input)
        {
            var text = input.GetRawText();
            if (Encoding.UTF8.GetByteCount(text) > 65536) throw Invalid("Capture rules exceed 64 KiB.");
            rules = input.Deserialize<CaptureRules>(JsonSyntax.Strict) ?? throw Invalid("Expected capture rules.");
        }
        if (rules.Regions.Count is < 1 or > 64 || request.Target != null && !rules.Regions.ContainsKey(request.Target))
            throw Invalid("Use 1..64 named regions and an exact region target for the crop.");
        var entries = rules.Regions.OrderBy(p => p.Key, StringComparer.Ordinal).ToArray();
        foreach (var (key, region) in entries)
        {
            JsonSyntax.Name(key, "regions");
            if (region == null || region.Allow < 0 || region.Allow > (long)region.Rect.Width * region.Rect.Height ||
                (region.Design == null) != (region.Runtime == null))
                throw Invalid($"{key}: use a valid pixel allowance and paired design/runtime geometry.");
        }
        var measured = RuntimeReview.Compare(expected, actual, entries.Select(p => p.Value.Rect), rules.Tolerance, ct);
        var findings = new List<Finding>();
        var rows = new List<object>();
        for (int i = 0; i < entries.Length; i++)
        {
            var (key, region) = entries[i];
            var delta = measured[i];
            var geometry = region.Design == null ? [] : RuntimeReview.CompareComponent(region.Design, region.Runtime!);
            var mismatch = delta.ChangedPixels > region.Allow;
            if (mismatch) findings.Add(new(key, "capture.pixels", $"at most {region.Allow}", $"{delta.ChangedPixels}", reference));
            foreach (var field in geometry)
                findings.Add(new(key, "capture." + field, "match design", "runtime differs", "input.regions." + key));
            var failed = mismatch || geometry.Count != 0;
            rows.Add(new
            {
                target = key,
                severity = failed ? "error" : delta.MaxChannelDelta > 0 ? "withinTolerance" : "match",
                evidence = "measured",
                delta,
                rules.Tolerance,
                region.Allow,
                geometry,
                correction = geometry.Count > 0 ? "Align the listed runtime dimensions with design metadata, then recapture." :
                    mismatch ? "Check viewport scale, selected state and theme against the reference, then recapture." : null
            });
        }
        byte[]? crop = null;
        if (request.Preview)
        {
            var key = request.Target ?? findings.FirstOrDefault()?.Target ?? entries[0].Key;
            var rect = rules.Regions[key].Rect;
            var width = Math.Min(512, rect.Width);
            var height = Math.Min(512, rect.Height);
            var image = RuntimeReview.Extract(actual, [new(rect.X, rect.Y, width, height)], 0, ct: ct)[0].Image;
            crop = PaintEngine.Png(width, height, image.Pixels.ToArray(), ct);
        }
        return new(new(Hash(JsonSerializer.SerializeToUtf8Bytes(rows)), "", Verdict(findings), entries.Length, entries.Length,
            [.. findings], findings.GroupBy(f => f.Rule).ToDictionary(g => g.Key, g => g.Count()), false,
            [], [], [], [], [], 0, null, null, [.. rows], ArtisticReview: "Judge readability and visual fit separately. Only named regions were measured."), crop);
    }
}
