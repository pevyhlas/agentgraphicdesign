using System.Net;
using System.Text;
using PV.AgentGraphicDesign.Core.Rendering;

namespace PV.AgentGraphicDesign.Core.Compiler;

public sealed partial class DesignService
{
    private sealed record Reading(string Target, string File, int Width, RasterLegibility.Measures Metrics);
    private sealed record Review(string File, string Reference, RasterLegibility.Measures Metrics,
        int? IslandDelta, int? HoleDelta, string[] Advisories, string Algorithm = "agd.raster-legibility.v1",
        int MinAlpha = 128, int ContrastThreshold = 3);

    private static Review[] CompareSizes(List<Reading> readings)
    {
        var reviews = new List<Review>();
        foreach (var group in readings.GroupBy(r => r.Target))
        {
            var reference = group.MaxBy(r => r.Width)!;
            foreach (var reading in group.OrderBy(r => r.Width))
            {
                var m = reading.Metrics;
                var notes = new List<string>();
                if (m.Unavailable != null) notes.Add(m.Unavailable);
                if (m.SinglePixelRuns > 0) notes.Add("thin-runs");
                if (m.SinglePixelGaps > 0) notes.Add("narrow-gaps");
                if (m.Grounds.Any(g => g.BelowThree > 0)) notes.Add("low-contrast");
                int? islands = null, holes = null;
                if (reading == reference) notes.Add(group.Count() == 1 ? "single-size" : "reference");
                else if (reference.Metrics.Unavailable != null || m.Unavailable == "full-mask")
                    notes.Add("comparison-unavailable");
                else
                {
                    islands = m.Islands - reference.Metrics.Islands;
                    holes = m.Holes - reference.Metrics.Holes;
                    if (islands < 0 || holes < 0) notes.Add("possible-loss-or-merge");
                    if (islands > 0 || holes > 0) notes.Add("additional-islands-or-holes");
                }
                reviews.Add(new(reading.File, reference.File, m, islands, holes, [.. notes]));
            }
        }
        return [.. reviews];
    }

    private static byte[] Gallery(string title, List<DeliveryFile> files, Review[] reviews)
    {
        static string Escape(string text) => WebUtility.HtmlEncode(text);
        var heading = Escape(title);
        var html = new StringBuilder($$"""
            <!doctype html>
            <html lang="en"><head><meta charset="utf-8">
            <meta http-equiv="Content-Security-Policy" content="default-src 'none'; img-src 'self' file:; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>{{heading}}</title>
            <style>
            *{box-sizing:border-box}body{margin:auto;max-width:90rem;padding:4vw;color:#182722;background:#f4f6f1;font:1rem/1.5 system-ui,sans-serif;overflow-wrap:anywhere}
            h1,h2{line-height:1.2}h1{font-size:clamp(2rem,4vw,4rem);margin:.4em 0}
            h2{font-size:1.1rem}a{color:#07594d}header{margin-bottom:2rem}p{max-width:75ch}
            main{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,21rem),1fr));gap:1rem}
            article{padding:1rem;background:white;border:1px solid #d5dad6;min-width:0}article.board{grid-column:1/-1}
            figure{margin:0;min-height:12rem;display:grid;place-items:center;background:repeating-conic-gradient(#e9ebe9 0 25%,#fafafa 0 50%) 0/24px 24px}
            img{max-width:100%;height:auto}strong{color:#824016}li{margin-block:.4rem}ul{padding-left:1.25rem}
            </style></head><body><header>Artwork review · {{files.Count}} images
            <h1><bdi>{{heading}}</bdi></h1>
            <p>Open a filename to inspect the original pixels. Large previews scale to fit.</p>
            """);
        if (reviews.Length > 0)
            html.Append("<p>Raster legibility v1 · Alpha ≥ 128. Counts use 8-connected islands and 4-connected holes. Changes relative to the widest image can indicate loss or merging. One-pixel runs and gaps include corners and diagonals. Contrast compares the silhouette with each ground. Review the artwork by eye.</p>");
        html.Append("</header><main>");
        foreach (var file in files.OrderByDescending(f => f.File == "board.png"))
        {
            var name = Escape(file.File);
            html.Append(file.File == "board.png" ? "<article class=\"board\">" : "<article>");
            html.Append($"<figure><img src=\"{name}\" alt=\"{name}\" width=\"{file.Width}\" height=\"{file.Height}\"></figure>");
            html.Append($"<h2><a href=\"{name}\">{name}</a></h2>{file.Width} × {file.Height} px · {file.Bytes} bytes");
            if (reviews.FirstOrDefault(r => r.File == file.File) is { } review)
            {
                var m = review.Metrics;
                html.Append($"<p>{m.ForegroundPixels}/{m.TotalPixels} pixels in mask · {m.Islands} islands · {m.Holes} holes</p>");
                if (review.IslandDelta != null)
                    html.Append(FormattableString.Invariant($"<p>Change from {Escape(review.Reference)}: islands {review.IslandDelta}, holes {review.HoleDelta}.</p>"));
                if (m.Unavailable == null)
                {
                    html.Append($"<p>One-pixel runs: {m.SinglePixelRuns} · Gaps: {m.SinglePixelGaps}</p><ul>");
                    foreach (var g in m.Grounds)
                        html.Append(FormattableString.Invariant($"<li>{g.Background}: {g.BelowThree} pixels below 3:1 · minimum {g.MinimumRatio}:1</li>"));
                    html.Append("</ul>");
                }
                else html.Append("<p>Foreground contrast and span evidence unavailable.</p>");
                if (review.Advisories.Length > 0)
                    html.Append($"<strong>{string.Join(" · ", review.Advisories).Replace('-', ' ')}</strong>");
            }
            html.Append("</article>");
        }
        return Encoding.UTF8.GetBytes(html.Append("</main></body></html>\n").ToString().ReplaceLineEndings("\n"));
    }
}
