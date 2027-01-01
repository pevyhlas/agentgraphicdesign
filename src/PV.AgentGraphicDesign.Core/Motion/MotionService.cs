using System.Text;
using System.Text.Json;
using PV.AgentGraphicDesign.Core.Artifacts;
using PV.AgentGraphicDesign.Core.Assets;
using PV.AgentGraphicDesign.Core.Authoring;
using PV.AgentGraphicDesign.Core.Compiler;
using PV.AgentGraphicDesign.Core.Language;
using PV.AgentGraphicDesign.Core.Persistence;
using PV.AgentGraphicDesign.Core.Platform;
using static PV.AgentGraphicDesign.Core.Compiler.DesignCompiler;
using static PV.AgentGraphicDesign.Core.Motion.PaintEngine;

namespace PV.AgentGraphicDesign.Core.Motion;

internal sealed record Exposure(string Key, string Cel, int Ticks, int[] Pivot, Dictionary<string, int[]>? Sockets = null);
internal sealed record Clip(string Key, string Direction, string Variant, bool Loop, Exposure[] Frames);
internal sealed record Sprite(int Version, string Key, int TicksPerSecond, Illustration[] Cels, Clip[] Clips,
    Illustration[]? Illustrations = null);
internal sealed record RevisionEdit(string Target, Paint? Layer = null, Exposure? Frame = null,
    Illustration? Cel = null, Clip? Clip = null, Illustration? Illustration = null, Adjustment? Adjustment = null);

internal static class MotionService
{
    private const int MaxSourceBytes = 256 * 1024;

    public const string Example = """
        {"version":1,"key":"pulse","ticksPerSecond":60,"cels":[
          {"version":1,"key":"dim","width":48,"height":48,"layers":[{"key":"glow","shape":"ellipse","rect":[12,12,24,24],"color":"#20C997FF"}]},
          {"version":1,"key":"bright","width":48,"height":48,"layers":[{"key":"glow","shape":"diamond","rect":[4,4,40,40],"color":"#FFD56AFF"}]}],
         "clips":[{"key":"idle","direction":"front","variant":"normal","loop":true,"frames":[
           {"key":"a","cel":"dim","ticks":15,"pivot":[24,24]},{"key":"b","cel":"bright","ticks":6,"pivot":[24,24]},
           {"key":"c","cel":"dim","ticks":9,"pivot":[24,24]}]}]}
        """;

    private static void Validate(Sprite sprite)
    {
        Key(sprite.Key);
        if (sprite.Version != 1 || sprite.TicksPerSecond is < 1 or > 1000000 ||
            sprite.Cels.Length is < 1 or > 64 || sprite.Clips.Length is < 1 or > 32)
            throw Invalid("Expected sprite v1, 1..1000000 Hz, 1..64 cels, 1..32 clips.");
        long budget = PixelBudget;
        if (sprite.Illustrations?.Length > 64) throw Invalid("Expected at most 64 illustrations.");
        var definitions = new HashSet<string>();
        foreach (var art in sprite.Illustrations ?? [])
        {
            if (art == null || !definitions.Add(art.Key)) throw Invalid("Expected unique illustrations.");
            Check(art, ref budget);
        }
        var names = new HashSet<string>();
        foreach (var cel in sprite.Cels)
        {
            if (cel == null || !names.Add(cel.Key) || cel.Width != sprite.Cels[0].Width || cel.Height != sprite.Cels[0].Height)
                throw Invalid("Expected unique cels of equal dimensions.");
            Check(cel, ref budget, definitions);
        }
        var clips = new HashSet<string>();
        int frames = 0;
        static bool Point(int[]? point) => point is { Length: 2 } && point.All(x => x is >= -8192 and <= 8192);
        foreach (var clip in sprite.Clips)
        {
            if (clip == null || !clips.Add(clip.Key) || clip.Frames.Length is < 1 or > 64 ||
                (frames += clip.Frames.Length) > 256)
                throw Invalid("Expected unique clips, 1..64 frames per clip and at most 256 frames.");
            Key(clip.Key);
            Key(clip.Direction);
            Key(clip.Variant);
            var keys = new HashSet<string>();
            foreach (var frame in clip.Frames)
            {
                if (frame == null || !keys.Add(frame.Key) || !names.Contains(frame.Cel) ||
                    frame.Ticks < 1 || !Point(frame.Pivot) || frame.Sockets?.Count > 16)
                    throw Invalid("Expected unique frames, existing cels, positive ticks, pivots and at most 16 sockets.");
                Key(frame.Key);
                foreach (var (socket, position) in frame.Sockets ?? [])
                {
                    Key(socket);
                    if (!Point(position)) throw Invalid("Invalid socket position.");
                }
            }
            var (width, height) = SheetSize(sprite.Cels[0], clip.Frames.Length);
            if ((long)width * height > 4_194_304)
                throw new DocumentEngineException(EngineErrors.ResourceLimit, "Sheet exceeds 4194304 pixels.");
        }
    }

    private static (int Width, int Height) SheetSize(Illustration art, int count)
    {
        int columns = (int)Math.Ceiling(Math.Sqrt(count));
        return (columns * art.Width, (count + columns - 1) / columns * art.Height);
    }

    private static T Read<T>(byte[] bytes) where T : class =>
        JsonSerializer.Deserialize<T>(bytes, JsonSyntax.Strict) ?? throw Invalid("Missing input.");

    private static Sprite Parse(byte[] bytes, bool still)
    {
        if (bytes.Length > MaxSourceBytes)
            throw new DocumentEngineException(EngineErrors.ResourceLimit, "Motion source exceeds 256 KiB. Reduce the source or replacement.");
        if (!still) return Read<Sprite>(bytes);
        var art = Read<Illustration>(bytes);
        return new(1, art.Key, 1, [art], [new("still", "front", "normal", false,
            [new("still", art.Key, 1, [art.Width / 2, art.Height / 2])])]);
    }

    private static byte[] Edit(Sprite sprite, RevisionEdit[] edits, bool still, byte[] source, JsonElement input)
    {
        if (edits.Length is < 1 or > 32) throw Invalid("Expected 1..32 edits.");
        var names = new HashSet<string>();
        var replacements = new Dictionary<string, byte[]>();
        for (int i = 0; i < edits.Length; i++)
        {
            var e = edits[i];
            if (e == null || !names.Add(e.Target) ||
                new object?[] { e.Layer, e.Frame, e.Cel, e.Clip, e.Illustration, e.Adjustment }.Count(v => v != null) != 1)
                throw Invalid("Use one replacement per unique target.");
            var parts = e.Target.Split('.');
            var cel = sprite.Cels.SingleOrDefault(a => a.Key == parts[0]);
            var clip = sprite.Clips.SingleOrDefault(a => a.Key == parts[0]);
            string celPath = still ? "" : $"/cels/{Array.IndexOf(sprite.Cels, cel)}";
            string clipPath = $"/clips/{Array.IndexOf(sprite.Clips, clip)}";
            void Replace(string path, string field)
            {
                if (replacements.Keys.Any(p => p == path || p.StartsWith(path + "/", StringComparison.Ordinal) ||
                    path.StartsWith(p + "/", StringComparison.Ordinal)))
                    throw Invalid("Overlapping replacements. Choose a whole object or its parts.");
                replacements.Add(path, Encoding.UTF8.GetBytes(input[i].GetProperty(field).GetRawText()));
            }
            if (e.Illustration != null && parts is ["illustrations", _] && e.Illustration.Key == parts[1] &&
                Array.FindIndex(sprite.Illustrations ?? [], a => a.Key == parts[1]) is >= 0 and var d)
                Replace($"/illustrations/{d}", "illustration");
            else if (e.Adjustment != null && cel != null && parts is [_, "adjustments", _] && e.Adjustment.Key == parts[2] &&
                Array.FindIndex(cel.Adjustments ?? [], a => a.Key == parts[2]) is >= 0 and var s)
                Replace($"{celPath}/adjustments/{s}", "adjustment");
            else if (e.Layer != null && cel != null && parts.Length == 2 && e.Layer.Key == parts[1] &&
                Array.FindIndex(cel.Layers, a => a.Key == parts[1]) is >= 0 and var l)
                Replace($"{celPath}/layers/{l}", "layer");
            else if (!still && e.Frame != null && clip != null && parts.Length == 2 && e.Frame.Key == parts[1] &&
                Array.FindIndex(clip.Frames, a => a.Key == parts[1]) is >= 0 and var f)
                Replace($"{clipPath}/frames/{f}", "frame");
            else if (e.Cel != null && cel != null && e.Cel.Key == e.Target)
                Replace(celPath, "cel");
            else if (!still && e.Clip != null && clip != null && e.Clip.Key == e.Target)
                Replace(clipPath, "clip");
            else throw Invalid("Unknown target or changed key. See design guide motion.");
        }
        return JsonSyntax.ReplaceValues(source, replacements, []);
    }

    private sealed class Evaluation(Sprite sprite, CancellationToken ct)
    {
        private readonly Dictionary<string, (Illustration, byte[])> _bases = [];
        internal Dictionary<string, byte[]> Cells { get; } = [];

        private (Illustration, byte[]) Resolve(string key)
        {
            if (!_bases.TryGetValue(key, out var item))
            {
                var art = sprite.Illustrations!.Single(a => a.Key == key);
                _bases[key] = item = (art, Draw(art, ct));
            }
            return item;
        }

        internal byte[] Render(string key)
        {
            if (!Cells.TryGetValue(key, out var pixels))
                Cells[key] = pixels = Draw(sprite.Cels.Single(c => c.Key == key), ct, Resolve);
            return pixels;
        }
    }

    internal static DesignResult Run(DesignRequest request, Func<string, string> resolve, CancellationToken ct,
        Func<DesignReport, int>? responseBytes = null)
    {
        bool still = request.Source.EndsWith(".art.json", StringComparison.Ordinal);
        bool create = request.Action == "create", write = create || request.Action == "edit";
        bool exporting = request.Action == "export";
        if (request.Action is not ("create" or "inspect" or "preview" or "edit" or "export" or "onion") ||
            (still && (request.Action == "onion" || request.Target != null)) ||
            request.Edits != null || request.Compare != null || request.Widths != null || request.Themes != null ||
            request.States != null || exporting != (request.Output != null) ||
            write && request.Input == null || !write && request.Action != "preview" && request.Input != null ||
            create && request.Expected != null)
            throw Invalid("Use create with input, inspect, preview, onion, edit with expected and input, or export to a new directory.");
        var path = resolve(request.Source);
        void Probe(string file, bool required) => AssetPaths.Inspect(file, false, required, PlatformCapability.NativePixels, ct);
        Probe(path, !create);
        byte[] ReadSource() => AtomicDocumentFile.ReadAllBytesBounded(path, MaxSourceBytes, ct);
        byte[] source = create ? Encoding.UTF8.GetBytes(request.Input!.Value.GetRawText()) : ReadSource();
        var revision = Hash(source);
        if (request.Expected != null && request.Expected != revision ||
            !create && request.Input != null && request.Expected == null)
            throw new DocumentEngineException("STALE_DESIGN", "Inspect the current source before editing.");
        var sprite = Parse(source, still);
        Validate(sprite);
        RevisionEdit[] edits = [];
        Sprite? before = null;
        if (!create && request.Input is { } input)
        {
            before = sprite;
            edits = input.Deserialize<RevisionEdit[]>(JsonSyntax.Strict) ?? throw Invalid("Expected an edit array.");
            source = Edit(sprite, edits, still, source, input);
            sprite = Parse(source, still);
            Validate(sprite);
        }
        var target = request.Target?.Split('.');
        var clip = target == null ? sprite.Clips[0] : sprite.Clips.SingleOrDefault(c => c.Key == target[0])
            ?? throw Invalid("Unknown clip.");
        if (target is { Length: > 2 } || request.Action == "onion" && target?.Length != 2)
            throw Invalid("Expected clip or clip.frame; onion requires clip.frame.");
        int index = target?.Length == 2 ? Array.FindIndex(clip.Frames, f => f.Key == target[1]) : -1;
        if (target?.Length == 2 && index < 0) throw Invalid("Unknown frame.");
        var frames = index < 0 ? clip.Frames : [clip.Frames[index]];
        var art = sprite.Cels[0];
        var (w, h) = SheetSize(art, frames.Length);
        var sheet = new byte[w * h * 4];
        var current = new Evaluation(sprite, ct);
        var prior = before == null ? null : new Evaluation(before, ct);
        long tick = clip.Frames.Take(Math.Max(0, index)).Sum(f => (long)f.Ticks);
        var timeline = new List<object>();
        var oldClip = before?.Clips.Single(c => c.Key == clip.Key);
        for (int i = 0; i < frames.Length; i++)
        {
            var frame = frames[i];
            ct.ThrowIfCancellationRequested();
            var rgba = current.Render(frame.Cel);
            int x = i % (w / art.Width) * art.Width, y = i / (w / art.Width) * art.Height;
            for (int row = 0; row < art.Height; row++)
                rgba.AsSpan(4 * row * art.Width, 4 * art.Width).CopyTo(sheet.AsSpan(4 * ((row + y) * w + x)));
            var old = oldClip?.Frames.SingleOrDefault(f => f.Key == frame.Key);
            int? pixelsChanged = null;
            if (old != null && before!.Cels[0].Width == art.Width && before.Cels[0].Height == art.Height)
            {
                var previous = prior!.Render(old.Cel);
                int count = 0;
                for (int k = 0; k < rgba.Length; k += 4)
                    if (!rgba.AsSpan(k, 4).SequenceEqual(previous.AsSpan(k, 4))) count++;
                pixelsChanged = count;
            }
            timeline.Add(new
            {
                frame.Key,
                frame.Cel,
                tick,
                frame.Ticks,
                previousTick = old == null ? (long?)null : oldClip!.Frames.TakeWhile(f => f.Key != old.Key).Sum(f => (long)f.Ticks),
                previousTicks = old?.Ticks,
                previousCel = old?.Cel,
                previousPivot = old?.Pivot,
                previousSockets = old?.Sockets,
                pixelsChanged,
                frame.Pivot,
                frame.Sockets,
                x,
                y,
                rgbaSha256 = Hash(rgba)
            });
            tick += frame.Ticks;
        }
        var uses = sprite.Clips.SelectMany(c => c.Frames.Select(f => (f.Cel, Target: $"{c.Key}.{f.Key}")))
            .ToLookup(pair => pair.Cel, pair => pair.Target);
        object Details(bool authoring) => new
        {
            sprite.Key,
            art.Width,
            art.Height,
            clip = clip.Key,
            clip.Direction,
            clip.Variant,
            clip.Loop,
            sprite.TicksPerSecond,
            clips = sprite.Clips.Select(c => c.Key).ToArray(),
            illustrations = authoring ? sprite.Illustrations?.Select(a => new
            {
                a.Key,
                a.Width,
                a.Height,
                adjustments = a.Adjustments?.Select(s => s.Key).ToArray()
            }).ToArray() : null,
            cels = sprite.Cels.Select(a => new
            {
                a.Key,
                layers = a.Layers.Select(l => l.Key).ToArray(),
                @base = authoring ? a.Base : null,
                adjustments = authoring ? a.Adjustments?.Select(s => s.Key).ToArray() : null,
                uses = authoring && !still ? uses[a.Key].ToArray() : null
            }).ToArray(),
            timeline,
            removed = oldClip?.Frames.Select(f => f.Key).Except(clip.Frames.Select(f => f.Key)).ToArray()
        };
        byte[]? ghost = null;
        if (request.Action == "onion")
        {
            if (index == 0 && !clip.Loop) throw Invalid("No previous exposure.");
            ghost = current.Render(clip.Frames[(index + clip.Frames.Length - 1) % clip.Frames.Length].Cel);
        }
        var report = new DesignReport(write ? Hash(source) : revision, "", "pass", frames.Length, frames.Length,
            [], new Dictionary<string, int>(), write, [], edits.Select(e => e.Target).ToArray(), [], [], [], 0,
            null, request.Output, [Details(true)]);
        if (JsonSerializer.SerializeToUtf8Bytes(new DesignResult(report, null), JsonSerializerOptions.Web).Length > 524288 ||
            responseBytes?.Invoke(report) > 524288)
            throw new DocumentEngineException(EngineErrors.ResourceLimit,
                "Motion report exceeds 512 KiB. Nothing saved. For edits retry with target clip.frame or reduce the source.");
        bool preview = request.Preview || request.Action is "preview" or "onion";
        var png = exporting ? Png(w, h, sheet, ct) : null;
        byte[]? thumbnail = null;
        if (preview)
        {
            int scale = (Math.Max(w, h) + 511) / 512;
            if (scale == 1) thumbnail = png ?? Png(w, h, sheet, ct, ghost);
            else
            {
                int cols = (w + scale - 1) / scale, rows = (h + scale - 1) / scale;
                byte[] Reduce(byte[] data)
                {
                    var reduced = new byte[cols * rows * 4];
                    for (int y = 0; y < rows; y++)
                        for (int x = 0; x < cols; x++)
                            data.AsSpan(4 * scale * (y * w + x), 4).CopyTo(reduced.AsSpan(4 * (y * cols + x)));
                    return reduced;
                }
                thumbnail = Png(cols, rows, Reduce(sheet), ct, ghost == null ? null : Reduce(ghost));
            }
        }
        if (write)
        {
            var lockPath = resolve(path + ".lock");
            Probe(lockPath, false);
            using var guard = AtomicDocumentFile.AcquireExclusiveLock(lockPath, ct);
            Probe(path, !create);
            if (!create && Hash(ReadSource()) != revision)
                throw new DocumentEngineException("STALE_DESIGN", "Source changed during evaluation.");
            AtomicDocumentFile.WriteAtomic(path, Encoding.UTF8.GetString(source), !create, ct);
        }
        if (exporting)
            Publish(resolve(request.Output!), sprite, clip, frames, current.Cells, png!, Details(false), revision, still || index >= 0, ct);
        return new(report, thumbnail);
    }

    internal static void Publish(string output, Sprite sprite, Clip clip, Exposure[] frames, Dictionary<string, byte[]> cells,
        byte[] sheet, object map, string revision, bool still, CancellationToken ct)
    {
        if (Path.TrimEndingDirectorySeparator(output).EndsWith(".lock", StringComparison.OrdinalIgnoreCase))
            throw Invalid("A .lock path is reserved for guarded writes.");
        var parent = Path.GetDirectoryName(output) ?? throw Invalid("Missing output parent.");
        AssetPaths.Inspect(parent, true, true, PlatformCapability.NativePixels, ct);
        if (AssetPaths.Inspect(output, true, false, PlatformCapability.NativePixels, ct))
            throw Invalid("Choose a fresh output directory.");
        var stage = Path.Combine(parent, ".motion-" + Guid.NewGuid().ToString("N"));
        var payload = Path.Combine(stage, "payload");
        var art = sprite.Cels[0];
        Directory.CreateDirectory(stage);
        try
        {
            Directory.CreateDirectory(payload);
            File.WriteAllBytes(Path.Combine(stage, "sheet.png"), sheet);
            File.WriteAllBytes(Path.Combine(stage, "map.json"), JsonSerializer.SerializeToUtf8Bytes(map, JsonSyntax.Strict));
            Dictionary<string, ArtifactFileClaim> files = [];
            Dictionary<string, string> hashes = [];
            List<ArtifactFrame> sequence = [];
            foreach (var frame in frames)
            {
                if (!hashes.TryGetValue(frame.Cel, out var hash))
                {
                    var png = Png(art.Width, art.Height, cells[frame.Cel], ct);
                    hashes[frame.Cel] = hash = Hash(png);
                    if (!files.ContainsKey(hash))
                    {
                        var name = $"frame{files.Count}.png";
                        File.WriteAllBytes(Path.Combine(payload, name), png);
                        files[hash] = new(hash, name, png.Length);
                    }
                }
                sequence.Add(new(frame.Key, hash, frame.Ticks, new(frame.Pivot[0], frame.Pivot[1])));
            }
            var descriptor = new ProvidedArtifactDescriptor
            {
                Schema = ArtifactDescriptorContract.Schema,
                Version = 1,
                Profile = ArtifactDescriptorContract.Profile,
                AssetId = sprite.Key,
                Canvas = new(art.Width, art.Height, ArtifactDescriptorContract.Coordinates),
                CropOrigin = new(0, 0),
                Files = [.. files.Values],
                Still = still ? new(sequence[0].Name, sequence[0].FileSha256, sequence[0].Pivot) : null,
                Clip = still ? null : new(clip.Key, clip.Direction, clip.Variant, sprite.TicksPerSecond,
                    clip.Loop ? "forward-loop" : "forward-once-hold", [.. sequence]),
                Provenance = new() { Producer = new("agd-paint", "1"), RecipeSnapshotSha256 = revision }
            };
            var file = Path.Combine(payload, "artifact.json");
            File.WriteAllBytes(file, ArtifactDescriptorContract.SerializeCanonical(descriptor));
            var verified = ArtifactVerification.CheckAsync(file, ct).GetAwaiter().GetResult();
            VerifySheet(stage, sprite, clip, frames, sequence, verified, ct);
            ct.ThrowIfCancellationRequested();
            Directory.Move(stage, output);
        }
        finally { if (Directory.Exists(stage)) Directory.Delete(stage, true); }
    }

    private static void VerifySheet(string stage, Sprite sprite, Clip clip, Exposure[] frames,
        List<ArtifactFrame> sequence, ArtifactVerificationResult verified, CancellationToken ct)
    {
        using var map = Read<JsonDocument>(AtomicDocumentFile.ReadAllBytesBounded(Path.Combine(stage, "map.json"), 1048576, ct));
        var root = map.RootElement;
        var timeline = root.GetProperty("timeline");
        var sheet = RuntimeReview.DecodeCapture(AtomicDocumentFile.ReadAllBytesBounded(
            Path.Combine(stage, "sheet.png"), 24 * 1024 * 1024, ct), ct);
        var art = sprite.Cels[0];
        var (w, h) = SheetSize(art, frames.Length);
        if (sheet.Width != w || sheet.Height != h || timeline.GetArrayLength() != frames.Length ||
            root.GetProperty("width").GetInt32() != art.Width || root.GetProperty("height").GetInt32() != art.Height ||
            root.GetProperty("key").GetString() != sprite.Key || root.GetProperty("clip").GetString() != clip.Key ||
            root.GetProperty("direction").GetString() != clip.Direction || root.GetProperty("variant").GetString() != clip.Variant ||
            root.GetProperty("loop").GetBoolean() != clip.Loop || root.GetProperty("ticksPerSecond").GetInt32() != sprite.TicksPerSecond)
            throw Invalid("Sheet or map does not match the clip.");
        long tick = clip.Frames.TakeWhile(f => f.Key != frames[0].Key).Sum(f => (long)f.Ticks);
        var pixels = new byte[art.Width * art.Height * 4];
        for (int i = 0; i < frames.Length; i++)
        {
            ct.ThrowIfCancellationRequested();
            var frame = frames[i];
            int x = i % (w / art.Width) * art.Width, y = i / (w / art.Width) * art.Height;
            for (int row = 0; row < art.Height; row++)
                sheet.Pixels.Span.Slice(4 * ((y + row) * w + x), art.Width * 4).CopyTo(pixels.AsSpan(row * art.Width * 4));
            var rgbaSha256 = Hash(pixels);
            var expected = JsonSerializer.SerializeToElement(new
            {
                frame.Key,
                frame.Cel,
                tick,
                frame.Ticks,
                frame.Pivot,
                frame.Sockets,
                x,
                y,
                rgbaSha256
            }, JsonSyntax.Strict);
            var claim = sequence[i];
            if (!JsonElement.DeepEquals(expected, timeline[i]) || claim.Name != frame.Key || claim.DurationTicks != frame.Ticks ||
                claim.Pivot != new ArtifactPivot(frame.Pivot[0], frame.Pivot[1]) ||
                !verified.Files.Any(f => f.FileSha256 == claim.FileSha256 && f.RgbaSha256 == rgbaSha256))
                throw Invalid($"Sheet, map or payload mismatch at {frame.Key}.");
            tick += frame.Ticks;
        }
    }
}
