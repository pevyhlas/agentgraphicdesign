using System.Text;
using System.Text.Json;
using PV.AgentGraphicDesign.Core.Assets;
using PV.AgentGraphicDesign.Core.Authoring;
using PV.AgentGraphicDesign.Core.Language;
using PV.AgentGraphicDesign.Core.Layout;
using PV.AgentGraphicDesign.Core.Lint;
using PV.AgentGraphicDesign.Core.Paths;
using PV.AgentGraphicDesign.Core.Persistence;
using PV.AgentGraphicDesign.Core.Pixels;
using PV.AgentGraphicDesign.Core.Platform;
using PV.AgentGraphicDesign.Core.Rendering;
using PV.AgentGraphicDesign.Core.Serialization;
using static PV.AgentGraphicDesign.Core.Compiler.DesignCompiler;

namespace PV.AgentGraphicDesign.Core.Compiler;

public sealed record DesignRequest(string Action, string Source, string? Target = null, string? Expected = null,
    DesignEdit[]? Edits = null, bool Preview = false, string? Output = null, JsonElement? Input = null,
    int[]? Widths = null, string[]? Themes = null, string[]? States = null, string[]? Compare = null, string? Previous = null);

public sealed record DesignReport(string Revision, string ThemeRevision, string Verdict, int Checked, int Total,
    Finding[] Findings, IReadOnlyDictionary<string, int> Counts, bool Saved, Binding[] Map,
    string[] Changed, string[] Reflowed, Finding[] Added, Finding[] Resolved, int ReusedMeasurements,
    string? NativeSha256, string? Output, object[] Cases, int ReusedLayouts = 0, int ReusedEvaluations = 0,
    bool ReusedPreview = false, string? ArtisticReview = null);
public sealed record DesignResult(DesignReport Report, byte[]? Thumbnail);

/// <summary>One operation over project files. All resolution, including derived paths, uses the caller's root policy.</summary>
public sealed partial class DesignService(ITextMeasurer measurer, IRenderer renderer, Func<string, string>? confine = null,
    IDesignSyntax? syntax = null, IContactSheetRenderer? sheets = null, DesignReuse? reuse = null,
    Func<DesignReport, int>? responseBytes = null)
{
    private readonly IDesignSyntax _syntax = syntax ?? new JsonSyntax();
    private sealed record Inputs(Design Design, Theme Theme, Dictionary<string, LinkedPng> Images,
        Dictionary<string, Artwork> Pins, ThemeException[] Exceptions, string ThemeRevision, string Revision,
        string ProductSource, HashSet<string> Themed);

    public static DesignRequest ReadRequest(string json) => JsonSerializer.Deserialize<DesignRequest>(json, JsonSyntax.Strict)
        ?? throw Invalid("Expected a design request.");
    private string Resolve(string path)
    {
        var result = confine == null ? PlatformPaths.FullPath(path) : confine(path);
        if (AtomicDocumentFile.IsReparsePoint(result)) throw Invalid("Refusing a linked design file.");
        return result;
    }

    private static T Read<T>(byte[] bytes) where T : class =>
        JsonSerializer.Deserialize<T>(bytes, JsonSyntax.Strict) ?? throw Invalid($"Missing {typeof(T).Name}.");

    private Inputs Load(string path, byte[] source, CancellationToken ct, AssetPathPolicy paths, string? alternate = null,
        string[]? testThemes = null, bool project = false)
    {
        var dir = Path.GetDirectoryName(path)!;
        var systemHash = "";
        var design = _syntax.Parse(source, name =>
        {
            if (!JsonSyntax.Key().IsMatch(name)) throw Invalid("Invalid system name.");
            var file = Resolve(Path.Combine(dir, name + ".system.json"));
            AssetPaths.Inspect(file, false, true, PlatformCapability.AssetPipeline, ct);
            paths.Check(file, ct);
            var data = AtomicDocumentFile.ReadAllBytesBounded(file, 65536, ct);
            systemHash = ":" + Hash(data);
            return data;
        });
        if (alternate != null) design = design with { Theme = alternate };
        if (!JsonSyntax.Key().IsMatch(design.Theme)) throw Invalid("Invalid theme key.");
        var themePath = Resolve(Path.Combine(dir, design.Theme + ".theme.json"));
        var themeExists = project ? Probe(themePath, ct, paths, required: design.Theme != "night") : File.Exists(themePath);
        var bytes = design.Theme == "night" && !themeExists
            ? Encoding.UTF8.GetBytes(DesignCatalog.Night) : AtomicDocumentFile.ReadAllBytesBounded(themePath, 65536, ct);
        var theme = Read<Theme>(bytes);
        foreach (var key in theme.Colors.Keys.Concat(theme.Spacing.Keys).Concat(theme.Type.Keys).Concat(theme.Roles.Keys))
            JsonSyntax.Name(key, "theme");
        var themeRevision = Hash(bytes);
        var exceptionPath = Resolve(path + ".exceptions.json");
        var hasExceptions = project ? Probe(exceptionPath, ct, paths, required: false) : File.Exists(exceptionPath);
        byte[] exceptions = hasExceptions ? AtomicDocumentFile.ReadAllBytesBounded(exceptionPath, 16384, ct) : "[]"u8.ToArray();
        var waivers = Read<ThemeException[]>(exceptions);
        if (waivers.Length > 32 || waivers.Any(e => e == null || string.IsNullOrWhiteSpace(e.Reason) || e.Reason.Length > 256))
            throw Invalid("Expected up to 32 scoped exceptions with reasons.");
        var images = new Dictionary<string, LinkedPng>();
        var pins = new Dictionary<string, Artwork>();
        var themed = new HashSet<string>(StringComparer.Ordinal);
        var assetHash = "";
        var assets = Elements(design.Root).Where(e => e.Kind == ElementKind.Image).Select(e => e.Value!).Distinct().ToArray();
        if (assets.Length > 0)
        {
            var manifestPath = Resolve(Path.Combine(dir, "design.assets.json"));
            Probe(manifestPath, ct, paths);
            var manifest = AtomicDocumentFile.ReadAllBytesBounded(manifestPath, JsonSyntax.LibraryLimit, ct);
            var library = JsonSyntax.ParseLibrary(manifest);
            assetHash = Hash(manifest);
            long pixels = 0;
            long size = 0;
            // A matrix may exclusively request other themes. Guard the manifest but load
            // media only for cases that actually run.
            if (testThemes == null || testThemes.Contains(design.Theme))
            {
                foreach (var key in assets)
                {
                    if (!library.TryGetValue(key, out var entry)) throw Invalid($"Missing asset pin for {key}.");
                    var replacement = entry.Themes.GetValueOrDefault(design.Theme);
                    if (replacement != null) themed.Add(key);
                    var pin = replacement ?? entry.Default;
                    pins.Add(key, pin);
                    images.Add(key, LoadPin(dir, key, pin, paths, ref pixels, ref size, ct));
                }
            }
        }
        // The build identity covers the bundled font set. System fonts are never searched.
        var productSource = Fingerprint($"{typeof(DesignService).Module.ModuleVersionId}:{renderer.GetType().Module.ModuleVersionId}:{Hash(source)}:{Hash(exceptions)}");
        // Guard edits and interactive evaluations with all selected files, including unused definitions.
        var revision = Fingerprint($"{productSource}:{assetHash}:{themeRevision}{systemHash}");
        return new(design, theme, images, pins, waivers, themeRevision, revision, productSource, themed);
    }

    private static IEnumerable<Element> Elements(Element root) => root.Children.SelectMany(Elements).Prepend(root);

    private static string Verdict(IEnumerable<Finding> findings) =>
        findings.Any(f => !f.Incomplete && f.Exception == null) ? "fail" : findings.Any(f => f.Incomplete) ? "incomplete" : "pass";

    private Compilation Evaluate(Inputs inputs, DesignCompiler compiler, ref long budget, CancellationToken ct, bool cache = false)
    {
        ct.ThrowIfCancellationRequested();
        if (cache && reuse?.Evaluation(inputs.Revision, ref budget) is { } hit)
        {
            compiler.ReusedEvaluations++;
            return hit;
        }
        var result = compiler.Compile(inputs.Design, inputs.Theme, inputs.Images, ct);
        var cost = (long)inputs.Design.Width * inputs.Design.Height;
        var sourcePixels = result.Map.Where(item => item.Kind == "Image").Sum(item =>
        {
            var image = inputs.Images[item.Value!];
            return (long)image.Width * image.Height;
        });
        foreach (var item in result.Map)
        {
            ct.ThrowIfCancellationRequested();
            if (item.Kind == "Image")
            {
                var image = inputs.Images[item.Value!];
                var cell = RuntimeReview.Extract(image.CopyPixels(), [new PixelRect(0, 0, image.Width, image.Height)],
                    inputs.Pins[item.Value!].Border, ct: ct).Single();
                if (cell.BorderViolations > 0 || cell.VisiblePixels == 0)
                    result.Findings.Add(new(item.Target, "framing", "visible art and clear border",
                        $"{cell.VisiblePixels} visible, {cell.BorderViolations} border violations", item.Source));
            }
            if (item.Kind != "Text") continue;
            if (sourcePixels > RenderedTextContrast.MaxExpandedImagePixels ||
                cost > RenderedTextContrast.MaxPixelsPerPass || (budget -= cost) < 0)
            {
                result.Findings.Add(new(item.Target, "contrast", "4.5", "probe budget exhausted", item.Source, true));
                continue;
            }
            var probe = RenderedTextContrast.Assess(result.Document, item.Id, renderer, "#FFFFFF", cancellationToken: ct);
            if (!probe.Passed) result.Findings.Add(new(item.Target, "contrast", "4.5",
                probe.MinimumRatio?.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) ?? probe.Status,
                item.Source, probe.Samples == 0 || probe.MinimumRatio == null));
        }
        foreach (var waiver in inputs.Exceptions)
        {
            var i = result.Findings.FindIndex(f => f.Rule == waiver.Rule && f.Target == waiver.Target && !f.Incomplete && f.Exception == null);
            if (waiver.Rule == "exception" || waiver.Design != inputs.Design.Root.Key || waiver.ThemeRevision != inputs.ThemeRevision || i < 0)
                result.Findings.Add(new(waiver.Target, "exception", "active finding and matching design/theme", "expired or unused", ""));
            else result.Findings[i] = result.Findings[i] with { Exception = waiver.Reason };
        }
        if (cache) reuse?.Evaluation(inputs.Revision, ref budget, result);
        return result;
    }

    public DesignResult Run(DesignRequest request, CancellationToken ct = default) =>
        Run(request, ct, new AssetPathPolicy());

    internal DesignResult Run(DesignRequest request, CancellationToken ct, AssetPathPolicy paths)
    {
        var action = request.Action;
        if (action == "film") return FilmReview(request, ct);
        if (action == "matrix") return Matrix(request, ct);
        if (action == "gallery") return Gallery(request, ct, paths);
        if (action is "setup" or "link" or "trace" or "stage")
            return Workflow(request, ct);
        if (request.Source.EndsWith(".delivery.json", StringComparison.Ordinal))
            return Delivery(request, ct);
        if (request.Source.EndsWith(".project.json", StringComparison.Ordinal))
            return Project(request, ct, paths);
        if (request.Previous != null) throw Invalid("previous requires a project build or diff.");
        if (Path.GetFileName(request.Source) == "design.assets.json")
            return Library(request, ct, paths);
        if (action == "capture") return Capture(request, ct);
        if (request.Source.EndsWith(".sprite.json", StringComparison.Ordinal) ||
            request.Source.EndsWith(".art.json", StringComparison.Ordinal))
            return Motion.MotionService.Run(request, Resolve, ct, responseBytes);
        var creating = action == "create";
        var write = action == "edit" || creating;
        var edits = request.Edits;
        if (action is not ("create" or "inspect" or "preview" or "edit" or "check" or "review" or "test" or "uses" or "export") ||
            !request.Source.EndsWith(".design.json", StringComparison.Ordinal) ||
            creating != request.Input.HasValue || (action == "export") != (request.Output != null) ||
            action is not ("preview" or "edit") && edits != null || action == "edit" && edits == null ||
            action != "test" && (request.Widths != null || request.Themes != null || request.States != null) ||
            request.Compare != null && (action is not ("check" or "review") || request.Compare.Length is < 1 or > 7 ||
                request.Compare.Any(p => p == null || !p.EndsWith(".design.json", StringComparison.Ordinal))) ||
            action == "uses" && request.Target == null || request.Target != null && action is not ("inspect" or "uses" or "review" or "preview"))
            throw Invalid("Check action, .design.json source and allowed arguments. See design guide.");
        var path = Resolve(request.Source);
        byte[] ReadSource() => AtomicDocumentFile.ReadAllBytesBounded(path, 262144, ct);
        var source = creating ? Encoding.UTF8.GetBytes(request.Input!.Value.GetRawText()) : ReadSource();
        var original = Load(path, source, ct, paths, testThemes: action == "test" ? request.Themes : null);
        if (request.Expected != null && original.Revision != request.Expected || edits != null && request.Expected == null)
            throw new DocumentEngineException("STALE_DESIGN", "Inspect again before editing. Source or dependencies changed.");
        var compiler = new DesignCompiler(measurer, reuse);
        var budget = 33554432L;
        Compilation? before = null;
        var inputs = original;
        if (edits != null)
        {
            before = Evaluate(original, compiler, ref budget, ct, true);
            source = _syntax.Edit(source, original.Design, edits);
            inputs = Load(path, source, ct, paths);
            budget = 33554432L;
        }
        // A matrix evaluates only its requested combinations. The authored size may be unusable.
        var current = action == "test" ? null : Evaluate(inputs, compiler, ref budget, ct, action != "export");
        if (action == "review")
            current = current! with { Findings = [.. current.Findings, .. DesignReview.Local(current)] };
        var native = current == null ? null : DocumentSerializer.Serialize(current.Document);
        if (native != null && Encoding.UTF8.GetByteCount(native) > AtomicLimit) throw Invalid("Native output exceeds 16 MiB.");
        var visible = current?.Map ?? [];
        if (request.Target is { } target)
        {
            visible = visible.Where(m => action == "uses" ? m.Uses.Contains(target) :
                m.Target == target || m.Target.StartsWith(target + ".", StringComparison.Ordinal)).ToArray();
            if (action != "uses" && visible.Length == 0) throw Invalid("Unknown target. Inspect the root to list keys.");
        }
        List<object> cases = [];
        List<ContactSheetEntry> gallery = [];
        List<Finding> caseFindings = [];
        var caseTotal = 0;
        var caseChecked = 0;
        var verdict = current == null ? "pass" : Verdict(current.Findings);
        void Record(string label, Inputs sample, Compilation run, string? state = null)
        {
            var status = Verdict(run.Findings);
            if (status == "fail" || verdict == "pass") verdict = status;
            caseFindings.AddRange(run.Findings.Select(f => f with { Case = label }));
            var covered = run.Map.Count(m => !run.Findings.Any(f => f.Target == m.Target && f.Incomplete));
            caseChecked += covered;
            caseTotal += run.Map.Length;
            cases.Add(new
            {
                label,
                theme = sample.Design.Theme,
                width = sample.Design.Width,
                state,
                sample.ThemeRevision,
                sample.Revision,
                checkedSlots = covered,
                status,
                total = run.Map.Length,
                count = run.Findings.Count,
                counts = run.Findings.GroupBy(f => f.Rule).ToDictionary(g => g.Key, g => g.Count()),
                first = run.Findings.FirstOrDefault(f => !f.Incomplete && f.Exception == null)
                    ?? run.Findings.FirstOrDefault(f => f.Incomplete)
            });
            if (request.Preview && action != "review") gallery.Add(new(run.Document, label));
        }
        if (request.Compare != null && action == "review")
        {
            foreach (var other in request.Compare)
            {
                var file = Resolve(other);
                var sample = Load(file, AtomicDocumentFile.ReadAllBytesBounded(file, 262144, ct), ct, paths);
                var reference = compiler.Compile(sample.Design, sample.Theme, sample.Images, ct);
                current!.Findings.AddRange(DesignReview.Compare(current, reference, sample.Design.Root.Key));
            }
            verdict = Verdict(current!.Findings);
        }
        else if (request.Compare != null)
        {
            Record(inputs.Design.Root.Key, inputs, current!);
            var names = new HashSet<string> { inputs.Design.Root.Key };
            foreach (var other in request.Compare)
            {
                var file = Resolve(other);
                var sample = Load(file, AtomicDocumentFile.ReadAllBytesBounded(file, 262144, ct), ct, paths);
                if (sample.ThemeRevision != inputs.ThemeRevision || !names.Add(sample.Design.Root.Key))
                    throw Invalid("Compare designs with distinct root keys and the same exact theme revision.");
                Record(sample.Design.Root.Key, sample, Evaluate(sample, compiler, ref budget, ct));
            }
        }
        if (action == "test")
        {
            budget = 33554432L;
            var widths = request.Widths ?? [inputs.Design.Width];
            var themes = request.Themes ?? [inputs.Design.Theme];
            var states = request.States ?? ["authored"];
            if (widths.Length is < 1 or > 8 || themes.Length is < 1 or > 8 || states.Length is < 1 or > 8 ||
                widths.Length * themes.Length * states.Length > 8 || widths.Any(w => w is < 1 or > 4096) ||
                themes.Concat(states).Any(s => s == null || !JsonSyntax.Key().IsMatch(s)))
                throw Invalid("Expected 1..8 combinations of positive widths, themes and state keys.");
            foreach (var theme in themes.Distinct())
            {
                var alt = theme == inputs.Design.Theme ? inputs : Load(path, source, ct, paths, theme);
                foreach (var state in states.Distinct())
                    foreach (var width in widths.Distinct().Order())
                    {
                        Element Apply(Element e) => e with { State = state, Children = e.Children.Select(Apply).ToArray() };
                        var test = alt.Design with { Width = width, Root = request.States == null ? alt.Design.Root : Apply(alt.Design.Root) };
                        var sample = alt with { Design = test };
                        var label = $"{theme} {state} {width}";
                        try
                        {
                            Record(label, sample, Evaluate(sample, compiler, ref budget, ct), request.States == null ? null : state);
                        }
                        catch (DocumentEngineException error) when (error.Code == "DESIGN_LAYOUT")
                        {
                            var first = new Finding(error.Message.Split(':')[0], "layout", "positive track size", "no layout space",
                                error.Data["source"] as string ?? "", Case: label);
                            var total = Elements(test.Root).Count();
                            caseTotal += total;
                            caseFindings.Add(first);
                            cases.Add(new { label, theme, state, width, status = "fail", first, total, checkedSlots = 0, untested = total });
                            verdict = "fail";
                        }
                    }
            }
        }
        bool reusedPreview = false;
        byte[] Preview()
        {
            string? focus = action is "preview" or "review" ? request.Target : null;
            if (action == "review" && focus == null)
                focus = current!.Findings.Select(f => f.Target).FirstOrDefault(t => current.Map.Any(m => m.Target == t));
            var key = inputs.Revision + ":" + focus;
            if (reuse?.Preview(key) is { } cached)
            {
                reusedPreview = true;
                return cached;
            }
            var image = focus != null && action != "uses"
                ? DesignReview.Crop(current!, current!.Map.Single(m => m.Target == focus), renderer, ct)
                : renderer.Render(current!.Document, new RenderOptions
                {
                    SystemFonts = false,
                    Scale = Math.Min(1, 512d / Math.Max(inputs.Design.Width, inputs.Design.Height))
                }, ct).Data;
            return reuse?.Preview(key, image) ?? image;
        }
        var thumbnail = gallery.Count > 0
            ? (sheets ?? throw Invalid("A contact sheet renderer is required.")).Render(gallery,
                new ContactSheetOptions
                {
                    Labels = true,
                    CellSize = gallery.Count > 4 ? 138 : 216,
                    Columns = gallery.Count > 4 ? 3 : 2,
                    SystemFonts = false
                }, ct).Data
            : cases.Count == 0 && (request.Preview || action == "preview")
            ? Preview() : null;
        var reflow = before == null ? [] : current!.Map.Where(m => before.Map.Single(b => b.Target == m.Target).Bounds != m.Bounds)
            .Select(m => m.Target).ToArray();
        var findings = cases.Count == 0 ? current!.Findings : caseFindings;
        var affected = edits?.SelectMany(e => e.Set.Defaults == null ? [e.Target] :
            current!.Map.Where(m => m.Uses.Contains(e.Target)).Select(m => m.Target).Prepend(e.Target)).Distinct().ToArray() ?? [];
        var report = new DesignReport(write ? inputs.Revision : original.Revision, inputs.ThemeRevision, verdict,
            cases.Count == 0 ? current!.Map.Count(m => !findings.Any(f => f.Target == m.Target && f.Incomplete)) : caseChecked,
            cases.Count == 0 ? current!.Map.Length : caseTotal,
            [.. findings], findings.GroupBy(f => f.Rule).ToDictionary(g => g.Key, g => g.Count()), write,
            action is "inspect" or "uses" ? visible.Select(m => m with
            {
                Uses = [.. m.Uses],
                Effective = new Dictionary<string, object>(m.Effective)
            }).ToArray() : [], affected,
            reflow, before == null ? [] : findings.Except(before.Findings).ToArray(),
            before == null ? [] : before.Findings.Except(findings).ToArray(), compiler.ReusedMeasurements,
            native == null ? null : Hash(Encoding.UTF8.GetBytes(native)), request.Output, [.. cases],
            compiler.ReusedLayouts, compiler.ReusedEvaluations, reusedPreview,
            action == "review" ? "Pending visual judgment. Inspect the hierarchy, silhouette and cohesion of the set." : null);
        if (write)
        {
            using var guard = AtomicDocumentFile.AcquireExclusiveLock(Resolve(path + ".lock"), ct);
            paths.Invalidate();
            if (Resolve(path) != path || !creating && Load(path, ReadSource(), ct, paths).Revision != original.Revision ||
                Load(path, source, ct, paths).Revision != inputs.Revision)
                throw new DocumentEngineException("STALE_DESIGN", "Design inputs changed during evaluation.");
            AtomicDocumentFile.WriteAtomic(path, Encoding.UTF8.GetString(source), !creating, ct);
        }
        else if (request.Output != null)
        {
            if (!request.Output.EndsWith(".agd.json", StringComparison.Ordinal)) throw Invalid("Export to a fresh .agd.json snapshot.");
            var destination = Resolve(request.Output);
            Resolve(destination + ".lock");
            AtomicDocumentFile.Create(destination, current!.Document, Resolve, ct);
        }
        return new(report, thumbnail);
    }

    private const int AtomicLimit = 16 * 1024 * 1024;
}
