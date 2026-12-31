using System.Text;
using System.Text.Json;
using PV.AgentGraphicDesign.Core.Assets;
using PV.AgentGraphicDesign.Core.Documents;
using PV.AgentGraphicDesign.Core.Language;
using PV.AgentGraphicDesign.Core.Persistence;
using PV.AgentGraphicDesign.Core.Platform;
using PV.AgentGraphicDesign.Core.Rendering;
using PV.AgentGraphicDesign.Core.Serialization;
using PV.AgentGraphicDesign.Core.Validation;
using static PV.AgentGraphicDesign.Core.Compiler.DesignCompiler;

namespace PV.AgentGraphicDesign.Core.Compiler;

public sealed partial class DesignService
{
    private sealed record Catalog(int Version, Dictionary<string, Family> Families);
    private sealed record Family(Dictionary<string, string> Subjects, Dictionary<string, Variant> Variants,
        int[] Scales, int[]? Slice = null);
    private sealed record Variant(string? Theme = null, string? State = null, Dictionary<string, string>? Sources = null);
    private sealed record Product(string Target, string File, string Key, int Width, int Height, int[]? Slice = null,
        string? Sha256 = null, int Bytes = 0);
    private sealed record Inventory(int Version, Product[] Products);
    private sealed record Job(Product Product, Document Document, int Scale, string[] Uses);

    private static void Simple(string? key)
    {
        if (key == null || !JsonSyntax.Key().IsMatch(key)) throw Invalid("Use case-sensitive simple keys up to 64 characters.");
    }

    private static bool Includes(string key, string? prefix) =>
        prefix == null || key == prefix || key.StartsWith(prefix + ".", StringComparison.Ordinal);

    private static string Fingerprint(string text) => Hash(Encoding.UTF8.GetBytes(text));

    private static bool Probe(string file, CancellationToken ct, bool directory = false, bool required = true) =>
        AssetPaths.Inspect(file, directory, required, PlatformCapability.AssetPipeline, ct);

    private DesignResult Project(DesignRequest request, CancellationToken ct)
    {
        var build = request.Action == "build";
        var impact = request.Action == "impact";
        var diff = request.Action == "diff";
        if (!build && !impact && !diff && request.Action != "inspect" ||
            build != (request.Output != null) || impact && string.IsNullOrEmpty(request.Target) ||
            diff && request.Previous == null || request.Previous != null && !build && !diff ||
            (request.Previous != null) != (request.Expected != null) ||
            request.Edits != null || request.Input != null || request.Preview || request.Compare != null ||
            request.Widths != null || request.States != null || request.Themes != null)
            throw Invalid("Use inspect, impact --target KEY, build -o NEW or diff. Supply previous and its independently retained expected index digest together.");

        var path = Resolve(request.Source);
        Probe(path, ct);
        var root = Path.GetDirectoryName(path)!;
        var bytes = AtomicDocumentFile.ReadAllBytesBounded(path, 262144, ct);
        var catalog = Read<Catalog>(bytes);
        if (catalog.Version != 1 || catalog.Families.Count is < 1 or > 128) throw Invalid("Expected project v1 with 1..128 families.");
        var previous = request.Previous == null ? null : Resolve(request.Previous);
        var old = new Dictionary<string, Product>(StringComparer.Ordinal);
        if (previous != null)
        {
            Probe(previous, ct, true);
            var file = Resolve(Path.Combine(previous, "index.json"));
            Probe(file, ct);
            var index = AtomicDocumentFile.ReadAllBytesBounded(file, 524288, ct);
            if (Hash(index) != request.Expected) throw Invalid("Previous index changed. Restore the verified generation or build cold.");
            var inventory = Read<Inventory>(index);
            if (inventory.Version != 1 || inventory.Products.Length is < 1 or > 512) throw Invalid("Expected a v1 build index.");
            long totalBytes = 0;
            foreach (var item in inventory.Products)
                if (item == null || item.Sha256?.Length != 64 || item.Bytes is < 1 or > AtomicLimit ||
                    (totalBytes += item.Bytes) > 134217728 || !old.TryAdd(item.Target, item))
                    throw Invalid("Invalid previous build entry.");
        }

        var destination = request.Output == null ? null : Resolve(request.Output);
        if (destination != null)
        {
            if (Probe(destination, ct, true, false) || previous != null && AssetPaths.Overlaps(previous, destination))
                throw Invalid("Use a fresh output directory separate from the previous build.");
            Probe(Path.GetDirectoryName(destination)!, ct, true);
        }
        var jobs = Expand(catalog, root, impact ? null : request.Target, ct);
        if (impact) jobs.RemoveAll(j => !j.Uses.Any(key => Includes(key, request.Target)));
        if (jobs.Count == 0 && !impact && !diff) throw Invalid("No matching targets. Inspect the project first.");
        var rows = new List<object>();
        var counts = new Dictionary<string, int>();
        var products = new List<Product>();
        var changed = new List<string>();
        var stage = destination == null ? null : Resolve(Path.Combine(Path.GetDirectoryName(destination)!, ".agd-" + Guid.NewGuid().ToString("N")));
        var revision = Fingerprint(Hash(bytes) + string.Concat(jobs.Select(j => j.Product.Key)));
        void Count(string status) => counts[status] = counts.GetValueOrDefault(status) + 1;
        if (stage != null) Directory.CreateDirectory(stage);
        try
        {
            long outputBytes = 0;
            foreach (var job in jobs)
            {
                ct.ThrowIfCancellationRequested();
                var product = job.Product;
                var status = "planned";
                byte[]? png = null;
                if (build || diff)
                {
                    status = "added";
                    if (old.Remove(product.Target, out var prior))
                    {
                        status = "changed";
                        if (prior with { Sha256 = null, Slice = null, Bytes = 0 } == product with { Slice = null } &&
                            (prior.Slice ?? []).SequenceEqual(product.Slice ?? []))
                        {
                            var file = Resolve(Path.Combine(previous!, product.File));
                            status = "damaged";
                            if (Probe(file, ct, required: false) && new FileInfo(file).Length == prior.Bytes)
                            {
                                var data = AtomicDocumentFile.ReadAllBytesBounded(file, prior.Bytes, ct);
                                if (Hash(data) == prior.Sha256)
                                {
                                    status = build ? "reused" : "unchanged";
                                    png = data;
                                }
                            }
                        }
                    }
                    if (png == null) changed.Add(product.Target);
                }
                if (stage != null)
                {
                    if (png == null)
                    {
                        var result = renderer.Render(job.Document, new() { Scale = job.Scale, SystemFonts = false, StrictFonts = true }, ct);
                        if (result.Width != product.Width || result.Height != product.Height || result.Diagnostics.Count != 0)
                            throw Invalid($"{product.Target}: unexpected dimensions or render diagnostics: {result.Diagnostics.FirstOrDefault()?.Message}");
                        png = result.Data;
                    }
                    if (png.Length > AtomicLimit || (outputBytes += png.Length) > 134217728)
                        throw Invalid("PNG byte budget exceeded.");
                    product = product with { Sha256 = Hash(png), Bytes = png.Length };
                    WriteChecked(Path.Combine(stage, product.File), png, ct);
                    products.Add(product);
                }
                Count(status);
                rows.Add(new
                {
                    product.Target,
                    product.File,
                    product.Width,
                    product.Height,
                    product.Slice,
                    product.Sha256,
                    status,
                    uses = !build && !diff && !impact ? job.Uses : null
                });
            }
            if (diff)
                foreach (var removed in old.Keys.Where(key => Includes(key, request.Target)).Order(StringComparer.Ordinal))
                {
                    Count("removed");
                    rows.Add(new { target = removed, status = "removed" });
                    changed.Add(removed);
                }
            if (stage != null)
            {
                var index = JsonSerializer.SerializeToUtf8Bytes(new Inventory(1, [.. products]), JsonSyntax.Strict);
                if (index.Length > 524288) throw Invalid("Build index too large.");
                WriteChecked(Path.Combine(stage, "index.json"), index, ct);
                revision = Hash(index);
                ct.ThrowIfCancellationRequested();
                Directory.Move(stage, destination!);
            }
        }
        finally { if (stage != null && Directory.Exists(stage)) Directory.Delete(stage, true); }
        return new(new(revision, "", "pass", rows.Count, rows.Count, [], counts, build, [], [.. changed], [], [], [], 0,
            null, request.Output, [.. rows]), null);
    }

    private static void WriteChecked(string file, byte[] bytes, CancellationToken ct)
    {
        using (var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write)) stream.Write(bytes);
        if (!AtomicDocumentFile.ReadAllBytesBounded(file, bytes.Length, ct).AsSpan().SequenceEqual(bytes))
            throw Invalid("Staged output mismatch.");
    }

    private List<Job> Expand(Catalog catalog, string root, string? filter, CancellationToken ct)
    {
        var jobs = new List<Job>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long pixels = 0, inputBytes = 0, loweredBytes = 0, nodes = 0, dependencyBytes = 0;
        var compiler = new DesignCompiler(measurer);
        foreach (var (familyKey, family) in catalog.Families.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            Simple(familyKey);
            if (family == null || family.Subjects.Count == 0 || family.Variants.Count == 0 ||
                family.Scales.Length is < 1 or > 4 || family.Scales.Any(s => s is < 1 or > 4) ||
                family.Slice != null && (family.Slice.Length != 4 || family.Slice.Any(s => s is < 0 or > 8192)))
                throw Invalid($"{familyKey}: expected subjects, variants, scales 1..4 and optional slice [left,top,right,bottom].");
            foreach (var (variantKey, variant) in family.Variants.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                Simple(variantKey);
                if (variant == null || variant.Sources?.Any(p => !family.Subjects.ContainsKey(p.Key) || p.Value == null) == true)
                    throw Invalid($"{variantKey}: override existing subjects only.");
                if (variant.Theme != null) Simple(variant.Theme);
                if (variant.State != null) Simple(variant.State);
                foreach (var (key, original) in family.Subjects.OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    Simple(key);
                    var source = variant.Sources?.GetValueOrDefault(key) ?? original;
                    var semantic = source?.EndsWith(".design.json", StringComparison.Ordinal) == true;
                    if (original == null || source == null || !semantic && (!source.EndsWith(".agd.json", StringComparison.Ordinal) ||
                        variant.Theme != null || variant.State != null))
                        throw Invalid("Use .design.json for theme or state variants, or standalone .agd.json.");
                    var path = AssetPaths.Resolve(root, source);
                    Document? doc = null;
                    int count = 0;
                    string[] uses = [];
                    string identity = "";
                    foreach (var scale in family.Scales.Order())
                    {
                        var target = $"{familyKey}.{key}.{variantKey}.{scale}x";
                        if (!names.Add(target) || names.Count > 512) throw Invalid($"Duplicate, aliased or excessive target: {target}.");
                        var file = target + ".png";
                        AssetPaths.Resolve(root, file);
                        if (!Includes(target, filter)) continue;
                        if (doc == null)
                        {
                            Probe(Resolve(path), ct);
                            var data = AtomicDocumentFile.ReadAllBytesBounded(path, semantic ? 262144 : AtomicLimit, ct);
                            if ((inputBytes += data.Length) > 67108864) throw Invalid("Project source budget exceeded.");
                            if (semantic)
                            {
                                var inputs = Load(path, data, ct, variant.Theme);
                                var design = inputs.Design;
                                if (variant.State is { } state)
                                {
                                    Element Apply(Element e) => e with { State = state, Children = e.Children.Select(Apply).ToArray() };
                                    design = design with { Root = Apply(design.Root) };
                                }
                                var result = compiler.Compile(design, inputs.Theme, inputs.Images, ct);
                                if (result.Findings.Any(f => f.Rule == "state")) throw Invalid($"{target}: undeclared state.");
                                doc = result.Document;
                                identity = inputs.Revision;
                                var deps = result.Map.SelectMany(m => m.Uses).ToHashSet(StringComparer.Ordinal);
                                deps.Add(source);
                                deps.Add(design.Theme + ".theme.json");
                                deps.Add(source + ".exceptions.json");
                                if (design.SystemName != null) deps.Add(design.SystemName + ".system.json");
                                foreach (var asset in inputs.Images.Keys)
                                {
                                    deps.Add("design.assets.json");
                                    deps.Add("assets." + asset);
                                    deps.Add(inputs.Pins[asset].File);
                                }
                                if (deps.Count > 512) throw Invalid("Too many dependencies in one design.");
                                uses = [.. deps.Order(StringComparer.Ordinal)];
                            }
                            else
                            {
                                doc = DocumentSerializer.TryDeserialize(data).Document ?? throw Invalid($"Invalid native source {source}.");
                                var validation = DocumentValidator.Validate(doc);
                                if (!validation.IsValid) throw Invalid(validation.Errors[0].Message);
                                uses = [source];
                                identity = Hash(data);
                            }
                            if ((loweredBytes += Encoding.UTF8.GetByteCount(DocumentSerializer.Serialize(doc))) > 67108864)
                                throw Invalid("Expanded document budget exceeded.");
                            count = DocumentIndex.Build(doc).Count;
                        }
                        if ((nodes += count) > AssetPipeline.MaxNodes ||
                            (dependencyBytes += JsonSerializer.SerializeToUtf8Bytes(uses).Length) > 2097152)
                            throw Invalid("Project exceeds 100,000 nodes or 2 MiB of dependency names. Select a smaller target.");
                        if (!RasterExportDimensions.TryMeasure(doc.Canvas.Width, doc.Canvas.Height, scale, out var size, out var error))
                            throw Invalid(error);
                        if ((pixels += size.Pixels) > 33554432 || size.Pixels > 8388608)
                            throw Invalid("Project pixel budget exceeded.");
                        var slice = family.Slice?.Select(n => n * scale).ToArray();
                        if (slice != null && (slice[0] + slice[2] >= size.Width || slice[1] + slice[3] >= size.Height))
                            throw Invalid($"{target}: slice must leave a positive center.");
                        var stamp = new
                        {
                            core = typeof(DesignService).Module.ModuleVersionId,
                            renderer = renderer.GetType().AssemblyQualifiedName,
                            engine = renderer.GetType().Module.ModuleVersionId,
                            runtime = System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier,
                            source,
                            identity,
                            variant.State,
                            variant.Theme,
                            scale,
                            slice
                        };
                        var digest = Hash(JsonSerializer.SerializeToUtf8Bytes(stamp));
                        jobs.Add(new(new(target, file, digest, size.Width, size.Height, slice, null), doc, scale, uses));
                    }
                }
            }
        }
        return jobs;
    }
}
