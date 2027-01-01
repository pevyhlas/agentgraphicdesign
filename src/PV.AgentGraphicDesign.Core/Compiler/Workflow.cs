using System.Buffers.Binary;
using System.Reflection;
using System.Text.Json;
using PV.AgentGraphicDesign.Core.Assets;
using PV.AgentGraphicDesign.Core.Authoring;
using PV.AgentGraphicDesign.Core.Import;
using PV.AgentGraphicDesign.Core.Language;
using PV.AgentGraphicDesign.Core.Persistence;
using static PV.AgentGraphicDesign.Core.Compiler.DesignCompiler;

namespace PV.AgentGraphicDesign.Core.Compiler;

public sealed partial class DesignService
{
    private DesignResult Workflow(DesignRequest request, CancellationToken ct)
    {
        var link = request.Action == "link";
        var setup = request.Action == "setup";
        if (request.Input != null || request.Edits != null || request.Previous != null || request.Preview ||
            request.Compare != null || request.Widths != null || request.Themes != null || request.States != null ||
            (link || request.Action == "stage") != (request.Output != null) || link != (request.Expected != null) ||
            link && (request.Target == null || !request.Source.EndsWith(".png", StringComparison.Ordinal)) ||
            setup && request.Target != null ||
            !setup && !link && !request.Source.EndsWith(".workflow.json", StringComparison.Ordinal))
            throw Invalid("Use setup FILE, link FILE.png --target KEY --expected SHA256 -o NEW, or trace/stage FILE.workflow.json. See guide workflow.");
        var paths = new AssetPathPolicy();
        var source = Resolve(request.Source);
        Probe(source, ct, paths);
        if (setup)
        {
            var bytes = AtomicDocumentFile.ReadAllBytesBounded(source, 16384, ct);
            try { return Setup(bytes); }
            catch (InvalidOperationException) { throw Invalid("Use valid UTF-8 project requirements."); }
        }
        if (link) return Link(request, source, paths, ct);
        return SelectAssets(request, source, paths, ct);
    }

    internal static DesignResult Setup(byte[] bytes)
    {
        using var json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 4, AllowDuplicateProperties = false });
        var root = json.RootElement;
        static string Name(JsonElement field) =>
            field.ValueKind == JsonValueKind.String && field.GetString() is { Length: > 0 and <= 80 } s &&
            s.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_') ? s : throw Invalid("Invalid package or capability name.");
        static bool IsRevision(string value) =>
            value.Length == 40 && value.All(c => char.IsAsciiDigit(c) || c is >= 'a' and <= 'f');
        if (root.ValueKind != JsonValueKind.Object ||
            root.EnumerateObject().Any(p => p.Name is not ("version" or "tool" or "package" or "revision" or "requires")) ||
            !root.TryGetProperty("version", out var version) || version.ValueKind != JsonValueKind.Number ||
            !version.TryGetInt32(out var v) || v != 1 || !root.TryGetProperty("tool", out var tool) ||
            tool.ValueKind != JsonValueKind.String || !tool.ValueEquals("agd"))
            throw Invalid("Expected project requirements v1 for agd. See guide workflow.");
        var parts = (typeof(DesignService).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion ?? "unknown").Split('+', 2);
        var package = parts[0];
        var revision = parts.Length == 2 && IsRevision(parts[1]) ? parts[1] : "unknown";
        string[] capabilities = ["project.check", "assets.trace", "assets.stage", "image.link", "delivery.review", "project.build", "review.matrix", "film.render", "film.edit", "film.production", "film.assess", "film.artwork", "film.view", "artwork.library", "review.gallery", "motion.illustrations"];
        var problems = new List<string>();
        if (root.TryGetProperty("package", out var requested) && Name(requested) != package)
            problems.Add($"Use package {requested.GetString()} (found {package}).");
        if (root.TryGetProperty("revision", out var pin))
        {
            var expected = Name(pin);
            if (!IsRevision(expected)) throw Invalid("Expected lowercase 40-hex source revision.");
            if (expected != revision) problems.Add($"Use a build of {expected} (found {revision}).");
        }
        if (root.TryGetProperty("requires", out var requires))
        {
            if (requires.ValueKind != JsonValueKind.Array || requires.GetArrayLength() > 32)
                throw Invalid("Expected up to 32 capability names.");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var value in requires.EnumerateArray())
            {
                var name = Name(value);
                if (!seen.Add(name)) throw Invalid("Duplicate capability.");
                if (!capabilities.Contains(name)) problems.Add($"Use a build supporting {name}.");
            }
        }
        var result = new { tool = "agd", package, revision, capabilities, pass = problems.Count == 0, problems };
        var findings = problems.Select(p => new Finding("agd", "project.requirements", p, "mismatch", "setup")).ToArray();
        return new(new(Hash(JsonSerializer.SerializeToUtf8Bytes(result)), "", Verdict(findings), 1, 1, findings,
            new Dictionary<string, int>(), false, [], [], [], [], [], 0, null, null, [result]), null);
    }

    private DesignResult Link(DesignRequest request, string source, AssetPathPolicy paths, CancellationToken ct)
    {
        var key = JsonSyntax.Name(request.Target!, "target");
        var original = AtomicDocumentFile.ReadAllBytesBounded(source, SvgResourcePolicy.MaxDecodedImageBytes + 16, ct);
        var digest = Hash(original);
        if (request.Expected != digest) throw new DocumentEngineException("IMAGE_HASH_MISMATCH", "Check the original PNG pin.");
        // Validate framing, all CRCs and the IDAT stream before walking complete chunks.
        // Preserve the stored samples (including hidden RGB) and remove only full-precision sBIT.
        var decoded = RuntimeReview.Decode(original, ct, false, 4194304);
        var copy = original;
        for (var offset = 8; offset < original.Length;)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(original.AsSpan(offset)) + 12;
            if (original.AsSpan(offset + 4, 4).SequenceEqual("sBIT"u8))
            {
                copy = [.. original.AsSpan(0, offset), .. original.AsSpan(offset + length)];
                break;
            }
            offset += length;
        }
        var linked = LinkedPng.FromBytes(copy, Hash(copy), ct);
        if (linked.Width != decoded.Width || linked.Height != decoded.Height || !linked.Rgba.SequenceEqual(decoded.Pixels.Span))
            throw Invalid("Linked sample mismatch.");
        var pin = new Artwork("image.png", linked.Sha256, linked.Width, linked.Height, "provenance.json");
        var manifest = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, Artwork> { [key] = pin }, JsonSyntax.Strict);
        var record = new
        {
            version = 1,
            key,
            originalSha256 = digest,
            pin,
            removedSignificantBitsChunk = copy != original,
            samplesEqual = true,
            producerVerified = false,
            manifestSha256 = Hash(manifest)
        };
        var evidence = JsonSerializer.SerializeToUtf8Bytes(record, JsonSyntax.Strict);
        PublishDelivery(request.Output!, new()
        {
            ["image.png"] = copy,
            ["design.assets.json"] = manifest,
            ["provenance.json"] = evidence
        }, paths, ct);
        return new(new(Hash(evidence), "", "pass", 1, 1, [], new Dictionary<string, int> { ["files"] = 3 },
            true, [], [], [], [], [], 0, null, request.Output, [record]), null);
    }
}
