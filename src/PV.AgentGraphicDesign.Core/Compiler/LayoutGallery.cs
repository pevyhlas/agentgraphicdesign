using System.Text.Json;
using PV.AgentGraphicDesign.Core.Assets;
using PV.AgentGraphicDesign.Core.Authoring;
using PV.AgentGraphicDesign.Core.Language;
using PV.AgentGraphicDesign.Core.Persistence;
using static PV.AgentGraphicDesign.Core.Compiler.DesignCompiler;

namespace PV.AgentGraphicDesign.Core.Compiler;

public sealed partial class DesignService
{
    private sealed record LayoutView(string Root, string Revision, string ThemeRevision, int Width, int Height,
        string? File, string? Sha256, Finding[] Findings);
    private sealed record LayoutSlot(string Kind, string State, Box Bounds, Typeface? Type);
    private sealed record LayoutPair(string Target, string Status, LayoutSlot? Before, LayoutSlot? After);
    private sealed record LayoutCase(string Label, string Theme, string? State, int Width, string Status,
        LayoutView? Reference, LayoutView Current, int? ChangedPixels, LayoutPair[] Slots,
        Finding[] Gaps, Finding[] Added, Finding[] Continuing, Finding[] Resolved);

    private DesignResult Gallery(DesignRequest request, CancellationToken ct, AssetPathPolicy paths)
    {
        if (!request.Source.EndsWith(".design.json", StringComparison.Ordinal) ||
            request.Compare is not [string reference] || !reference.EndsWith(".design.json", StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(request.Output) || request.Preview || request.Expected != null ||
            request.Previous != null || request.Input != null || request.Edits != null)
            throw Invalid("Use gallery CURRENT.design.json --compare BEFORE.design.json -o NEW. See guide gallery.");
        if (request.Target != null) JsonSyntax.Name(request.Target, "target");
        static int Axis<T>(T[]? values)
        {
            if (values == null) return 1;
            if (values.Length is < 1 or > 8 || values.Distinct().Count() != values.Length)
                throw Invalid("Gallery axes require 1..8 distinct values.");
            return values.Length;
        }
        if (Axis(request.Widths) * Axis(request.Themes) * Axis(request.States) > 8 ||
            request.Widths?.Any(w => w is < 1 or > 4096) == true)
            throw Invalid("Use up to eight pairs with widths in 1..4096.");
        foreach (var key in (request.Themes ?? []).Concat(request.States ?? [])) Simple(key);
        var source = Resolve(request.Source);
        var prior = Resolve(reference);
        var output = Path.TrimEndingDirectorySeparator(Resolve(request.Output));
        if (AssetPaths.Overlaps(output, source) || AssetPaths.Overlaps(output, prior))
            throw Invalid("Keep the gallery separate from both sources.");
        Probe(source, ct, paths);
        var data = AtomicDocumentFile.ReadAllBytesBounded(source, 262144, ct);
        var baseline = Probe(prior, ct, paths, required: false)
            ? AtomicDocumentFile.ReadAllBytesBounded(prior, 262144, ct) : null;
        var themes = request.Themes?.Order(StringComparer.Ordinal).ToArray();
        var initial = Load(source, data, ct, paths, themes?.First(), project: true);
        themes ??= [initial.Design.Theme];
        var widths = request.Widths?.Order().ToArray() ?? [initial.Design.Width];
        string?[] states = request.States?.Order(StringComparer.Ordinal).ToArray() ?? [null];
        var files = new Dictionary<string, byte[]>();
        long bytes = 0;
        void Add(string name, byte[] content)
        {
            var limit = name.EndsWith(".png", StringComparison.Ordinal) ? AtomicLimit : 2 * 1024 * 1024;
            if (content.Length > limit) throw AssetManifest.Limit("gallery file bytes", limit);
            if ((bytes += content.Length) > 134217728) throw AssetManifest.Limit("gallery bytes", 134217728);
            files.Add(name, content);
        }

        var rows = new List<LayoutCase>();
        var compiler = new DesignCompiler(measurer);
        long currentBudget = 33554432, priorBudget = 33554432;
        foreach (var theme in themes)
        {
            var current = theme == initial.Design.Theme ? initial : Load(source, data, ct, paths, theme, project: true);
            var before = baseline == null ? null : Load(prior, baseline, ct, paths, theme, project: true);
            if (widths.Sum(w => (long)w) * (current.Design.Height + (before?.Design.Height ?? 0)) * themes.Length * states.Length > 32000000 ||
                (long)widths[^1] * Math.Max(current.Design.Height, before?.Design.Height ?? 0) > 8388608)
                throw Invalid("Gallery exceeds 32 million combined pixels or 8,388,608 per canvas.");
            foreach (var state in states)
                foreach (var width in widths)
                {
                    var label = FormattableString.Invariant($"{theme} {state ?? "(authored)"} {width}");
                    var id = FormattableString.Invariant($"case-{rows.Count + 1:D2}");
                    var now = RenderLayout(current, state, width, label, id + "-current.png", compiler,
                        ref currentBudget, Add, ct, out var currentMap);
                    Binding[] priorMap = [];
                    var then = before == null ? null : RenderLayout(before, state, width, label, id + "-reference.png",
                        compiler, ref priorBudget, Add, ct, out priorMap);
                    int? changed = null;
                    if (then?.File != null && now.File != null && then.Height == now.Height)
                    {
                        var a = RuntimeReview.DecodeScreenshot(files[then.File], ct);
                        var b = RuntimeReview.DecodeScreenshot(files[now.File], ct);
                        changed = RuntimeReview.Compare(a, b, [new(0, 0, width, now.Height)], 0, ct)[0].ChangedPixels;
                    }
                    rows.Add(PairLayouts(label, theme, state, request.Target, changed,
                        then, priorMap, before, now, currentMap, current));
                }
        }
        var findings = rows.SelectMany(r => r.Current.Findings.Concat(r.Gaps)).ToArray();
        var counts = findings.GroupBy(f => f.Rule).ToDictionary(g => g.Key, g => g.Count());
        var verdict = Verdict(findings);
        var summary = rows.Select(r => (object)new
        {
            r.Label,
            r.Theme,
            r.State,
            r.Width,
            r.Status,
            r.ChangedPixels,
            reference = r.Reference?.Revision,
            current = r.Current.Revision,
            changed = r.Slots.Where(p => p.Status == "changed").Select(p => p.Target),
            gaps = r.Gaps.Length,
            added = r.Added.Length,
            continuing = r.Continuing.Length,
            resolved = r.Resolved.Length
        }).ToArray();
        var report = new DesignReport("", "", verdict, rows.Count(r => r.Gaps.Length == 0 &&
            !r.Current.Findings.Any(f => f.Incomplete)), rows.Count, findings, counts, true, [],
            [.. rows.SelectMany(r => r.Slots).Where(p => p.Status == "changed").Select(p => p.Target).Distinct()],
            [.. rows.SelectMany(r => r.Slots).Where(p => p.Status == "changed" && p.Before?.Bounds != p.After?.Bounds)
                .Select(p => p.Target).Distinct()],
            [.. rows.SelectMany(r => r.Added)], [.. rows.SelectMany(r => r.Resolved)], 0, null,
            Path.GetFileName(output), summary, ArtisticReview: "Inspect both layouts at native size. Changed pixels require visual review.");
        Add("index.html", LayoutHtml(rows, verdict, request.Target));
        Add("index.json", JsonSerializer.SerializeToUtf8Bytes(new
        {
            version = 1,
            verdict,
            target = request.Target,
            counts,
            cases = rows,
            files = files.ToDictionary(p => p.Key, p => Hash(p.Value))
        }, JsonSyntax.Strict));
        var result = new DesignResult(report with { Revision = Hash(files["index.json"]) }, null);
        if (JsonSerializer.SerializeToUtf8Bytes(result, JsonSerializerOptions.Web).Length > 524288 ||
            galleryResponseBytes?.Invoke(result.Report) > 524288)
            throw AssetManifest.Limit("gallery result bytes", 524288);
        ct.ThrowIfCancellationRequested();
        PublishDelivery(output, files, paths, ct);
        return result;
    }

    private LayoutView RenderLayout(Inputs input, string? state, int width, string label, string file,
        DesignCompiler compiler, ref long budget, Action<string, byte[]> add, CancellationToken ct, out Binding[] map)
    {
        Element Apply(Element e) => e with { State = state!, Children = e.Children.Select(Apply).ToArray() };
        var design = input.Design with { Width = width, Root = state == null ? input.Design.Root : Apply(input.Design.Root) };
        Compilation run;
        try { run = Evaluate(input with { Design = design }, compiler, ref budget, ct); }
        catch (DocumentEngineException error) when (error.Code == "DESIGN_LAYOUT")
        {
            map = [];
            return new(design.Root.Key, input.Revision, input.ThemeRevision, width, design.Height, null, null,
                [new(error.Message.Split(':')[0], "layout", "positive track size", "no layout space",
                    error.Data["source"] as string ?? "", Case: label)]);
        }
        run.Findings.AddRange(DesignReview.Local(run));
        if (run.Findings.Count > 512) throw AssetManifest.Limit("gallery findings per render", 512);
        var image = renderer.Render(run.Document, new() { SystemFonts = false }, ct);
        if (image.Width != width || image.Height != design.Height) throw Invalid("Unexpected gallery render size.");
        foreach (var code in image.Diagnostics.Select(d => d.Code).Distinct())
            run.Findings.Add(new(design.Root.Key, "render", "no diagnostics", code, "", true));
        add(file, image.Data);
        map = run.Map;
        return new(design.Root.Key, input.Revision, input.ThemeRevision, width, design.Height, file, Hash(image.Data),
            [.. run.Findings.Select(f => f with { Case = label })]);
    }

    private static LayoutCase PairLayouts(string label, string theme, string? state, string? focus, int? changed,
        LayoutView? prior, Binding[] priorMap, Inputs? before, LayoutView current, Binding[] currentMap, Inputs after)
    {
        List<Finding> gaps = [], added = [], continuing = [], resolved = [];
        List<LayoutPair> slots = [];
        void Gap(string target, string reason) =>
            gaps.Add(new(target, "gallery", "paired evidence", reason, "", true, Case: label));
        if (changed == null)
            Gap(current.Root, prior == null ? "missing reference" :
                prior.File == null || current.File == null ? "layout unavailable" : "different canvas heights");
        foreach (var f in prior?.Findings ?? [])
            if (f.Incomplete) Gap(f.Target, "incomplete reference: " + f.Rule);

        static string Relative(string target) => target.IndexOf('.') is var i && i >= 0 ? target[i..] : "";
        var left = priorMap.ToDictionary(m => Relative(m.Target));
        var right = currentMap.ToDictionary(m => Relative(m.Target));
        var selected = left.Keys.Union(right.Keys).Where(k => Includes(current.Root + k, focus)).Order(StringComparer.Ordinal);
        foreach (var key in selected)
        {
            var a = left.GetValueOrDefault(key);
            var b = right.GetValueOrDefault(key);
            var target = current.Root + key;
            if (a == null || b == null || a.Kind != b.Kind)
            {
                if (prior?.File != null && current.File != null)
                    Gap(target, a == null ? "missing before" : b == null ? "missing now" : "different kind");
                slots.Add(new(target, "unpaired", Slot(a), Slot(b)));
                continue;
            }
            var same = a.Bounds == b.Bounds && a.State == b.State && a.Value == b.Value &&
                (a.Kind != "Image" || before!.Pins[a.Value!].Sha256 == after.Pins[b.Value!].Sha256) &&
                StyleValues(a) == StyleValues(b);
            slots.Add(new(target, same ? "same" : "changed", Slot(a), Slot(b)));

            var old = prior!.Findings.Where(f => f.Target == a.Target).ToArray();
            var now = current.Findings.Where(f => f.Target == b.Target).ToArray();
            // Ancestors supply geometry and background. Role policies bind on the slot itself.
            bool renderCovered = HasState(prior, a) && HasState(current, b);
            bool Comparable(Finding finding)
            {
                if (!Active(finding)) return false;
                if (finding.Rule == "framing") return true; // Measures the pin directly.
                if (finding.Rule.EndsWith(".role", StringComparison.Ordinal))
                    return RoleCovered(a, old, finding.Rule) && RoleCovered(b, now, finding.Rule);
                return renderCovered;
            }
            // A waiver or missing measurement blocks only the rule it affects.
            foreach (var f in now.Where(Comparable).DistinctBy(f => f.Rule))
            {
                if (old.Any(p => p.Rule == f.Rule && Active(p))) continuing.Add(f);
                else if (MeasuredWithoutFinding(old, f.Rule)) added.Add(f);
            }
            foreach (var f in old.Where(Comparable).DistinctBy(f => f.Rule))
                if (MeasuredWithoutFinding(now, f.Rule)) resolved.Add(f with { Target = target });
        }
        if (slots.Count == 0 && focus != null) Gap(focus, "unknown focus");
        return new(label, theme, state, current.Width, Verdict([.. current.Findings, .. gaps]),
            prior, current, changed, [.. slots], [.. gaps], [.. added], [.. continuing], [.. resolved]);

        static bool Active(Finding f) => !f.Incomplete && f.Exception == null;
        static bool HasState(LayoutView view, Binding slot) =>
            !view.Findings.Any(f => f.Incomplete && f.Rule == "state" && Includes(slot.Target, f.Target));
        static bool RoleCovered(Binding slot, Finding[] evidence, string rule) =>
            slot.CheckedRoles.Contains(rule) && !evidence.Any(f => f.Incomplete && f.Rule == "state");
        static bool MeasuredWithoutFinding(Finding[] evidence, string rule) =>
            !evidence.Any(f => f.Rule == rule ||
                f.Incomplete && (f.Rule, rule) is ("glyph", "ink") or ("font", "font.weight"));
        static string StyleValues(Binding item) => JsonSerializer.Serialize(item.Effective.OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => new { p.Key, value = JsonSerializer.SerializeToElement(p.Value).GetProperty("value") }));
        static LayoutSlot? Slot(Binding? item)
        {
            if (item == null) return null;
            var type = item.Kind != "Text" ? null : JsonSerializer.SerializeToElement(item.Effective["type"], JsonSyntax.Strict)
                .GetProperty("value").Deserialize<Typeface>(JsonSyntax.Strict);
            return new(item.Kind, item.State, item.Bounds, type);
        }
    }
}
