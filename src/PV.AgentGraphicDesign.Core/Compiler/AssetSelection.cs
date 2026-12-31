using System.Text.Json;
using PV.AgentGraphicDesign.Core.Assets;
using PV.AgentGraphicDesign.Core.Language;
using PV.AgentGraphicDesign.Core.Persistence;
using static PV.AgentGraphicDesign.Core.Compiler.DesignCompiler;

namespace PV.AgentGraphicDesign.Core.Compiler;

public sealed partial class DesignService
{
    private sealed record Route(string Runtime, string Output, string[] Sources, string Status, bool CustomFonts);
    private sealed record Dependency(string Source, string? Recipe, bool Missing, string[] Outputs);

    private DesignResult SelectAssets(DesignRequest request, string source, AssetPathPolicy paths, CancellationToken ct)
    {
        var root = Path.GetDirectoryName(source)!;
        var workflowBytes = AtomicDocumentFile.ReadAllBytesBounded(source, 262144, ct);
        var workflow = Read<AssetWorkflow>(workflowBytes);
        if (workflow.Version != 1 || workflow.Routes.Count is < 1 or > 512 || workflow.Groups?.Count > 128 ||
            workflow.Recipes?.Count > 512 || workflow.Manifest.Contains('/'))
            throw Invalid("Use workflow v1 with a sibling manifest, 1..512 routes, up to 128 groups and 512 recipes.");

        string Local(string? relative)
        {
            if (string.IsNullOrWhiteSpace(relative) || relative.Split('/').Any(s => s is "" or "."))
                throw Invalid("Use canonical relative paths with slash separators.");
            return Resolve(AssetPaths.Resolve(root, relative));
        }

        var manifestPath = Local(workflow.Manifest);
        Probe(manifestPath, ct, paths);
        var manifestBytes = AtomicDocumentFile.ReadAllBytesBounded(manifestPath, AssetPipeline.MaxManifestBytes, ct);
        var manifest = AssetManifest.Parse(manifestBytes);
        var generated = Local(manifest.OutputRoot);
        var baseline = workflow.Baseline == null ? null : Local(workflow.Baseline);
        var destination = request.Output == null ? null : Path.TrimEndingDirectorySeparator(Resolve(request.Output));
        if (baseline != null && AssetPaths.Overlaps(generated, baseline) ||
            destination != null && (AssetPaths.Overlaps(destination, generated) ||
            baseline != null && AssetPaths.Overlaps(destination, baseline)))
            throw Invalid("Keep the preview, baseline and generated output trees separate.");

        var byOutput = new Dictionary<string, AssetEntry>(StringComparer.Ordinal);
        var outputPaths = new HashSet<string>(AssetPathPolicy.Comparer);
        var spellings = new Dictionary<string, string>(AssetPathPolicy.Comparer);
        var uses = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var entry in manifest.Entries)
        {
            var output = Local(entry.Output);
            if (!entry.Output.StartsWith(manifest.OutputRoot + "/", StringComparison.Ordinal) ||
                !outputPaths.Add(output) || outputPaths.Any(p => p != output && AssetPaths.Overlaps(p, output)))
                throw Invalid($"Ambiguous or out-of-root output: {entry.Output}");
            byOutput.Add(entry.Output, entry);
            foreach (var name in entry.Sources.Distinct(StringComparer.Ordinal))
            {
                var input = Local(name);
                if (spellings.TryGetValue(input, out var spelling) && spelling != name ||
                    AssetPaths.Overlaps(input, generated) || AssetPathPolicy.Comparer.Equals(input, manifestPath) ||
                    destination != null && AssetPaths.Overlaps(input, destination))
                    throw Invalid($"Overlapping source: {name}");
                spellings[input] = name;
                if (!uses.TryGetValue(name, out var outputs)) uses[name] = outputs = [];
                outputs.Add(entry.Output);
            }
        }
        foreach (var (name, recipe) in workflow.Recipes ?? [])
            if (!uses.ContainsKey(name) || string.IsNullOrWhiteSpace(recipe) || recipe.Length > 256 || recipe.Any(char.IsControl))
                throw Invalid("Use short recipe labels on known sources.");

        var runtimePaths = new HashSet<string>(AssetPathPolicy.Comparer);
        var claimed = new HashSet<string>(AssetPathPolicy.Comparer);
        foreach (var (runtime, output) in workflow.Routes)
        {
            var path = Local(runtime);
            var product = Local(output);
            if (!runtimePaths.Add(path) || runtimePaths.Any(p => p != path && AssetPaths.Overlaps(p, path)) ||
                !claimed.Add(product) || outputPaths.Contains(product) && !byOutput.ContainsKey(output))
                throw Invalid($"Duplicate or aliased route: {runtime}");
        }
        var groups = workflow.Groups ?? [];
        foreach (var (name, members) in groups)
        {
            Simple(name);
            if (members == null || members.Length is < 1 or > 512 || members.Distinct().Count() != members.Length ||
                members.Any(p => p == null || !workflow.Routes.ContainsKey(p)))
                throw Invalid($"Expected distinct mapped runtime paths in group {name}.");
        }
        var selector = request.Target;
        IEnumerable<string> selected = selector switch
        {
            null => workflow.Routes.Keys,
            _ when selector.StartsWith("group:", StringComparison.Ordinal) && groups.TryGetValue(selector[6..], out var members) => members,
            _ when selector.StartsWith("source:", StringComparison.Ordinal) && uses.TryGetValue(selector[7..], out var outputs)
                => workflow.Routes.Where(pair => outputs.Contains(pair.Value)).Select(pair => pair.Key),
            _ when workflow.Routes.ContainsKey(selector) => [selector],
            _ => throw Invalid("Unknown target. Use an exact runtime path, group:KEY or source:PATH.")
        };
        var routes = new List<Route>();
        var entries = new List<AssetEntry>();
        var dependencies = new Dictionary<string, Dependency>(StringComparer.Ordinal);
        foreach (var runtime in selected.Order(StringComparer.Ordinal))
        {
            ct.ThrowIfCancellationRequested();
            var output = workflow.Routes[runtime];
            if (!byOutput.TryGetValue(output, out var entry))
            {
                routes.Add(new(runtime, output, [], "external", false));
                continue;
            }
            foreach (var name in entry.Sources)
            {
                if (!dependencies.ContainsKey(name))
                    dependencies.Add(name, new(name, workflow.Recipes?.GetValueOrDefault(name),
                        !Probe(Local(name), ct, paths, required: false), [.. uses[name]]));
            }
            var customFonts = entry.Options.SystemFonts == true || entry.Options.FontDirs?.Length > 0;
            var status = entry.Sources.Any(s => dependencies[s].Missing) ? "missing" : customFonts ? "customFonts" : "direct";
            routes.Add(new(runtime, output, entry.Sources, status, customFonts));
            entries.Add(entry);
        }
        if (routes.Count == 0) throw Invalid("No runtime paths map to that source.");
        var counts = routes.GroupBy(r => r.Status).ToDictionary(g => g.Key, g => g.Count());
        var plan = new
        {
            version = 1,
            scope = "selection",
            selector = selector ?? "all",
            routes,
            dependencies = dependencies.Values,
            workflowSha256 = Hash(workflowBytes),
            manifestSha256 = Hash(manifestBytes)
        };
        var revision = Hash(WorkflowIndex(plan));
        if (destination == null)
            return new(new(revision, "", "pass", routes.Count, routes.Count, [], counts, false, [], [], [], [], [],
                0, null, null, [plan], ArtisticReview: "Declared dependencies only. Stage direct routes for rendered evidence."), null);
        if (routes.Any(r => r.Status != "direct"))
            throw Invalid("Stage requires direct routes with present sources and bundled fonts. Trace the selection first.");

        var engine = new DocumentEngine(renderer: renderer, textMeasurer: measurer);
        var pipeline = new AssetPipeline(engine, new VectorAssetProducer(engine));
        var preview = new AssetPipeline.Preview(manifest with { Entries = entries }, new(), paths);
        var result = pipeline.PreviewAsync(manifestPath, preview, ct).GetAwaiter().GetResult();
        return StageAssets(destination, baseline, revision, routes, dependencies.Values, preview, result, ct);
    }

    private static byte[] WorkflowIndex(object result)
    {
        var data = JsonSerializer.SerializeToUtf8Bytes(result, JsonSyntax.Strict);
        if (data.Length > 1024 * 1024) throw AssetManifest.Limit("workflow report bytes", 1024 * 1024);
        return data;
    }
}
