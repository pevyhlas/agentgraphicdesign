using System.Net;
using System.Text;
using static System.FormattableString;

namespace PV.AgentGraphicDesign.Core.Compiler;

public sealed partial class DesignService
{
    private static byte[] MatrixGallery(List<MatrixRow> rows, string verdict, int batches)
    {
        static string Text(string? value) => WebUtility.HtmlEncode(value ?? "unavailable");
        static string Percent(double? value) => value.HasValue ? Invariant($"{value:0.##}%") : "unavailable";
        var html = new StringBuilder("""
            <!doctype html><html lang="en"><meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <meta http-equiv="Content-Security-Policy" content="default-src 'none'; img-src 'self' file:; style-src 'unsafe-inline'; base-uri 'none'">
            <title>Capture review</title>
            <style>
            *{box-sizing:border-box}body{margin:auto;max-width:1600px;padding:2vw;background:#131821;color:#e3eaf2;font:16px/1.5 system-ui}
            a{color:#8eddec}h1,h2,p{margin:.5rem 0}article{border-top:1px solid #495465;padding:1rem 0;margin-top:1rem;overflow-wrap:anywhere}
            h2{font-size:1.15rem}strong{color:#ffbf79}.match strong{color:#84dec3}label{margin-right:1rem}
            .strip{display:flex;flex-wrap:wrap;gap:12px}figure{max-width:100%;margin:0;min-width:0}figcaption{padding:6px 0}
            .scroll{overflow:auto;max-height:70vh;background:#252e3d}.canvas{position:relative;width:max-content;overflow:hidden}
            img{display:block}.mask{position:absolute;opacity:.85}.zoom{image-rendering:pixelated}
            #drift:not(:checked)~main .drift,#weak:not(:checked)~main .weak,#issues:checked~main .match{display:none}
            </style>
            <body><h1>Capture review</h1>
            """);
        html.Append(Invariant($"<p>{verdict} · {rows.Count} cases · {batches} batches · <a href=\"index.json\">Evidence index</a></p>"));
        html.Append("""
            <p>One image pixel per CSS pixel at native size. Scroll large captures. Inspect at 100% zoom.
            Style values come from the project. Mask measurements are advisory.</p>
            <input id="drift" type="checkbox" checked><label for="drift">Changed pixels (pink)</label>
            <input id="weak" type="checkbox" checked><label for="weak">Below 3:1 on any ground (amber)</label>
            <input id="issues" type="checkbox"><label for="issues">Hide matching cases</label><main>
            """);
        foreach (var row in rows)
        {
            html.Append($"<article class=\"{row.Status}\"><h2><strong>{row.Status}</strong> · {Text(row.Target)}</h2>");
            if (row.Source != null) html.Append($"<p>{Text(row.Source)}</p>");
            html.Append(Invariant($"<p>Expected {row.Size.Width} × {row.Size.Height} px. "));
            if (row.Delta is { } delta) html.Append(Invariant($"{delta.ChangedPixels} changed pixels. "));
            html.Append($"{Text(row.Next)}</p>");
            foreach (var s in row.Styles)
                html.Append($"<p>Declared {s.Field}: {Text(s.Reference)} → {Text(s.Actual)}; expected {Text(s.Expected)} ({s.Result}).</p>");
            if (row.Reading is { } reading)
            {
                foreach (var g in reading.Contrast)
                    html.Append($"<p>Foreground below 3:1 on {g.Background}: {Percent(g.ReferencePercent)} → {Percent(g.ActualPercent)}</p>");
                if (reading.Advisories.Length > 0) html.Append($"<p>{Text(string.Join(" · ", reading.Advisories))}</p>");
            }
            html.Append("<div class=\"strip\">");
            void Show(string label, string file, int w, int h, bool overlays = false, int scale = 1, string? panel = null)
            {
                html.Append(Invariant($"<figure><figcaption><a href=\"{file}\">{label}</a> · {w} × {h}</figcaption><div class=\"scroll\"><div class=\"canvas\">"));
                html.Append(Invariant($"<img class=\"zoom\" loading=\"lazy\" src=\"{panel ?? file}\" alt=\"{label}\" width=\"{w * scale}\" height=\"{h * scale}\">"));
                if (overlays)
                {
                    var x = scale == 1 ? 0 : row.Crop!.Value.X;
                    var y = scale == 1 ? 0 : row.Crop!.Value.Y;
                    void Mask(string kind, string src, string alt, int left, int top) =>
                        html.Append(Invariant($"<img class=\"mask zoom {kind}\" loading=\"lazy\" src=\"{src}\" style=\"left:{(left - x) * scale}px;top:{(top - y) * scale}px;transform-origin:0 0;transform:scale({scale})\" alt=\"{alt}\">"));
                    if (row.Weak != null && row.Reading?.Region is { } region)
                        Mask("weak", row.Weak, "Low contrast", region.X, region.Y);
                    if (row.Difference != null) Mask("drift", row.Difference, "Changed pixels", 0, 0);
                }
                html.Append("</div></div></figure>");
            }
            if (row.Reference is { } a) Show("Reference", a.File, a.Width, a.Height, panel: a.Panel);
            if (row.Actual is { } b) Show("Actual", b.File, b.Width, b.Height, true, panel: b.Panel);
            if (row.Detail != null && row.Crop is { } c)
                Show(Invariant($"Actual detail at {c.X}, {c.Y} · 4×"), row.Detail, c.Width, c.Height, true, 4);
            html.Append("</div></article>");
        }
        return Encoding.UTF8.GetBytes(html.Append("</main></body></html>").ToString());
    }
}
