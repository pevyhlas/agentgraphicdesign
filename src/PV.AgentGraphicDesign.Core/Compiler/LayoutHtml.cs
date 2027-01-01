using System.Net;
using System.Text;
using static System.FormattableString;

namespace PV.AgentGraphicDesign.Core.Compiler;

public sealed partial class DesignService
{
    private static byte[] LayoutHtml(List<LayoutCase> rows, string verdict, string? focus)
    {
        static string Text(string value) => WebUtility.HtmlEncode(value);
        var html = new StringBuilder("""
            <!doctype html><html lang="en"><meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <meta http-equiv="Content-Security-Policy" content="default-src 'none'; img-src 'self' file:; style-src 'unsafe-inline'; base-uri 'none'">
            <title>Layout review</title>
            <style>
            *{box-sizing:border-box}body{max-width:1640px;padding:3vw;margin:auto;background:#10141c;color:#e8edf7;
            font:16px/1.5 system-ui;overflow-wrap:anywhere;font-variant-numeric:tabular-nums}
            a{color:#93d6ff}h1,h2,p{margin:0 0 .6rem}h1{font-size:clamp(2rem,4vw,2.6rem);letter-spacing:-.04em}
            h2{font-size:1.35rem}nav{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(150px,100%),1fr));gap:.5rem;margin:1rem 0}
            nav a{padding:.4rem .6rem;background:#202936;border-radius:4px;font-size:.88rem;text-decoration:none}
            nav strong{display:block}nav a:hover,nav a:focus{outline:2px solid #93d6ff}
            article{margin-top:2rem;padding-top:1.25rem;border-top:1px solid #495465}strong{color:#ffc884}.pass{color:#7ee3b6}
            .pair{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:1rem;margin:1rem 0}
            figure{margin:0}figcaption{margin-bottom:.5rem}.frame{background:#242d3a;overflow:auto;max-height:75vh}
            img{display:block;max-width:100%;height:auto;margin:auto}#native:checked~main img{max-width:none}
            summary{cursor:pointer;color:#93d6ff}details{margin:1rem 0}dl{font-size:.92rem}dt{font-weight:600;margin-top:.7rem}
            dd{margin:0;color:#c5d0e1}li{margin:.25rem 0}ul{padding-left:1.3rem}
            @media(max-width:760px){.pair{grid-template-columns:minmax(0,1fr)}}
            </style><body><h1>Layout review</h1>
            """);
        html.Append(Invariant($"<p><strong class=\"{verdict}\">{verdict}</strong> · {rows.Count} pairs · <a href=\"index.json\">Evidence index</a></p>"));
        if (focus != null) html.Append($"<p>Focus: {Text(focus)}. Checks and pixel counts cover the full canvas.</p>");
        html.Append("<p>Review changes by eye. Open either image for the original PNG.</p><nav>");
        foreach (var row in rows)
            html.Append(Invariant($"<a href=\"#pair-{rows.IndexOf(row)}\">{Text(row.Label)}<strong class=\"{row.Status}\">{row.Status}</strong></a>"));
        html.Append("</nav><input type=\"checkbox\" id=\"native\"><label for=\"native\"> Native size (scroll large images)</label><main>");
        foreach (var row in rows)
        {
            html.Append(Invariant($"<article id=\"pair-{rows.IndexOf(row)}\"><h2>{Text(row.Label)} · <strong class=\"{row.Status}\">{row.Status}</strong></h2>"));
            html.Append(row.ChangedPixels is int pixels ? Invariant($"<p>{pixels} changed pixels</p>") : "<p>Pixel comparison unavailable</p>");
            html.Append("<div class=\"pair\">");
            void Show(string side, LayoutView? view)
            {
                if (view?.File == null) { html.Append($"<p>{side} unavailable</p>"); return; }
                html.Append(Invariant($"<figure><figcaption><a href=\"{view.File}\">{side} · {Text(view.Root)}</a> · {view.Width} × {view.Height}</figcaption>"));
                html.Append($"<div class=\"frame\"><img src=\"{view.File}\" alt=\"{side} layout\"></div></figure>");
            }
            Show("Reference", row.Reference);
            Show("Current", row.Current);
            html.Append("</div><ul>");
            void Note(string label, Finding f)
            {
                var detail = f.Exception != null ? " · exception: " + f.Exception : f.Incomplete ? " · incomplete" : "";
                html.Append($"<li><strong>{label}</strong> {Text(f.Target)} · {Text(f.Rule)}: {Text(f.Actual + detail)}</li>");
            }
            foreach (var f in row.Current.Findings)
                Note(row.Added.Contains(f) ? "Introduced" : row.Continuing.Contains(f) ? "Continuing" : "Current", f);
            foreach (var f in row.Resolved) Note("Resolved", f);
            foreach (var f in row.Gaps) Note("Gap", f);
            html.Append("</ul>");
            if (row.Reference?.Findings.Length > 0)
            {
                html.Append("<details><summary>Reference findings</summary><ul>");
                foreach (var f in row.Reference.Findings) Note("Reference", f);
                html.Append("</ul></details>");
            }
            html.Append("<details><summary>Type and bounds · x, y, width × height (px)</summary><dl>");
            foreach (var slot in row.Slots.OrderBy(s => s.Status == "same"))
            {
                html.Append($"<dt>{Text(slot.Target)} · {slot.Status}</dt><dd>Before: {Describe(slot.Before)}</dd><dd>After: {Describe(slot.After)}</dd>");
            }
            html.Append("</dl></details></article>");
            if (html.Length > 2097152) throw Assets.AssetManifest.Limit("gallery HTML bytes", 2097152);
        }
        return Encoding.UTF8.GetBytes(html.Append("</main></body></html>").ToString());

        static string Describe(LayoutSlot? slot)
        {
            if (slot == null) return "unavailable";
            var b = slot.Bounds;
            var type = slot.Type is { } t ? Invariant($" · {Text(t.Family)} {t.Size}px, weight {t.Weight}, line height {t.LineHeight}") : "";
            return Invariant($"{Text(slot.Kind)} · {Text(slot.State)}{type} · {b.X:0.##}, {b.Y:0.##}, {b.Width:0.##} × {b.Height:0.##}");
        }
    }
}
