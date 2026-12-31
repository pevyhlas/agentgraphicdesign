using System.Text.Json;
using PV.AgentGraphicDesign.Core.Motion;
using PV.AgentGraphicDesign.Core.Rendering;
using static PV.AgentGraphicDesign.Core.Compiler.DesignCompiler;

namespace PV.AgentGraphicDesign.Core.Compiler;

internal static class DesignReview
{
    internal static IEnumerable<Finding> Local(Compilation design)
    {
        foreach (var group in design.Map.Where(m => m.Target.Contains('.')).GroupBy(m => m.Target[..m.Target.LastIndexOf('.')]))
        {
            var items = group.ToArray();
            for (int i = 0; i < items.Length; i++)
            {
                var a = items[i].Bounds;
                foreach (var other in items.Skip(i + 1))
                {
                    var b = other.Bounds;
                    if (Math.Min(a.X + a.Width, b.X + b.Width) - Math.Max(a.X, b.X) > .5 &&
                        Math.Min(a.Y + a.Height, b.Y + b.Height) - Math.Max(a.Y, b.Y) > .5)
                        yield return new(items[i].Target, "overlap", "separate sibling bounds", other.Target, items[i].Source);
                }
            }
            var title = items.SingleOrDefault(m => m.Target.EndsWith(".title", StringComparison.Ordinal));
            var body = items.SingleOrDefault(m => m.Target.EndsWith(".body", StringComparison.Ordinal));
            if (title?.Kind == "Text" && body?.Kind == "Text" && Size(title) <= Size(body))
                yield return new(title.Target, "hierarchy", "review title emphasis", "title no larger than body", title.Source, true);
        }
    }

    private static double Size(Binding item) =>
        JsonSerializer.SerializeToElement(item.Effective["type"], JsonSerializerOptions.Web).GetProperty("value").GetProperty("size").GetDouble();

    internal static IEnumerable<Finding> Compare(Compilation design, Compilation reference, string label)
    {
        static string Relative(string target) => target.Contains('.') ? target[target.IndexOf('.')..] : "";
        var index = reference.Map.ToDictionary(m => Relative(m.Target));
        foreach (var item in design.Map)
        {
            if (!index.Remove(Relative(item.Target), out var other) || other.Kind != item.Kind)
            {
                yield return new(item.Target, "reference", "matching reference slot", "unmatched", item.Source, true, Case: label);
                continue;
            }
            foreach (var field in item.Effective.Keys.Union(other.Effective.Keys).Order(StringComparer.Ordinal))
            {
                string Value(Binding node) => node.Effective.TryGetValue(field, out var token)
                    ? JsonSerializer.SerializeToElement(token).GetProperty("value").GetRawText()
                    : field is "gap" or "padding" or "radius" ? "0" : "unset";
                if (Value(item) != Value(other))
                    yield return new(item.Target, "reference." + field, Value(other), Value(item), item.Source, Case: label);
            }
            var a = item.Bounds;
            var b = other.Bounds;
            if (Math.Abs(a.X - b.X) > 1 || Math.Abs(a.Y - b.Y) > 1 || Math.Abs(a.Width - b.Width) > 1 ||
                Math.Abs(a.Height - b.Height) > 1)
                yield return new(item.Target, "reference.bounds", JsonSerializer.Serialize(b), JsonSerializer.Serialize(a),
                    item.Source, Case: label);
        }
        foreach (var missing in index.Values)
            yield return new(design.Document.Name + Relative(missing.Target), "reference", missing.Kind, "missing", "", true, Case: label);
    }

    internal static byte[] Crop(Compilation run, Binding item, IRenderer renderer, CancellationToken ct)
    {
        int width = (int)run.Document.Canvas.Width, height = (int)run.Document.Canvas.Height;
        if ((long)width * height > 4_194_304) throw Invalid("Crop source exceeds 4194304 pixels.");
        var b = item.Bounds;
        int left = Math.Max(0, (int)Math.Floor(b.X) - 8), top = Math.Max(0, (int)Math.Floor(b.Y) - 8);
        int w = Math.Min(width, (int)Math.Ceiling(b.X + b.Width) + 8) - left;
        int h = Math.Min(height, (int)Math.Ceiling(b.Y + b.Height) + 8) - top;
        if (w < 1 || h < 1) throw Invalid("Target lies outside the canvas.");
        var rgba = renderer.Render(run.Document, new() { Format = RenderFormat.Rgba8, SystemFonts = false }, ct).Data;
        var stride = (Math.Max(w, h) + 511) / 512;
        var cols = (w + stride - 1) / stride;
        var rows = (h + stride - 1) / stride;
        var pixels = new byte[cols * rows * 4];
        for (int y = 0; y < rows; y++)
            for (int x = 0; x < cols; x++)
                rgba.AsSpan(4 * ((top + y * stride) * width + left + x * stride), 4)
                    .CopyTo(pixels.AsSpan(4 * (y * cols + x)));
        return PaintEngine.Png(cols, rows, pixels, ct);
    }
}
