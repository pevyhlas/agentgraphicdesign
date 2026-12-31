using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace PV.AgentGraphicDesign.Core.Language;

public sealed partial class JsonSyntax : IDesignSyntax
{
    internal static readonly JsonSerializerOptions Strict = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        MaxDepth = 32
    };

    [GeneratedRegex(@"\A" + DesignSchema.Segment + @"\z")]
    internal static partial Regex Key();

    internal static string Name(string value, string location)
    {
        if (value.Length > 256 || value.Split('.').Any(k => !Key().IsMatch(k)))
            throw new JsonException($"Invalid reference at {location}.");
        return value;
    }

    public Design Parse(byte[] source) => Parse(source, _ => throw new JsonException("Resolve the design system from its project."));

    public Design Parse(byte[] source, Func<string, byte[]> system)
    {
        if (source.Length > 262144) throw new JsonException("Design exceeds 256 KiB.");
        var root = JsonSerializer.Deserialize<JsonElement>(source, Strict);
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("version", out var version) ||
            version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var v) || v != 1)
            throw new JsonException("Expected version 1.");
        var theme = String(root, "theme", "");
        if (!Key().IsMatch(theme)) throw new JsonException("Expected a simple theme name.");
        if (!root.TryGetProperty("canvas", out var canvas) || canvas.ValueKind != JsonValueKind.Array ||
            canvas.GetArrayLength() != 2 || canvas.EnumerateArray().Any(n => n.ValueKind != JsonValueKind.Number ||
                !n.TryGetInt32(out var d) || d is < 1 or > 4096))
            throw new JsonException("canvas: expected [width,height] in 1..4096.");
        int count = 0;
        static Dictionary<string, Component> Definitions(JsonElement definitions)
        {
            // Optional style keys may be absent. No component field accepts an explicit null.
            static void CheckPresence(JsonElement value)
            {
                if (value.ValueKind == JsonValueKind.Null) throw new JsonException("Omit unset component properties.");
                if (value.ValueKind == JsonValueKind.Object)
                    foreach (var field in value.EnumerateObject()) CheckPresence(field.Value);
            }
            CheckPresence(definitions);
            return definitions.Deserialize<Dictionary<string, Component>>(Strict) ?? throw new JsonException("Missing components.");
        }
        var components = root.TryGetProperty("components", out var definitions) ? Definitions(definitions) : [];
        string? systemName = null;
        var shared = new Dictionary<string, string>();
        if (root.TryGetProperty("system", out _))
        {
            systemName = String(root, "system", "");
            if (!Key().IsMatch(systemName)) throw new JsonException("Expected a simple system name.");
            var library = JsonSerializer.Deserialize<JsonElement>(system(systemName), Strict);
            Fields(library, "system", "version", "components");
            if (!library.TryGetProperty("version", out var id) || id.GetRawText() != "1" ||
                !library.TryGetProperty("components", out var styles)) throw new JsonException("Expected system v1 with components.");
            foreach (var (key, value) in Definitions(styles))
            {
                if (!components.TryAdd(key, value)) throw new JsonException($"Duplicate system component {key}.");
                shared.Add(key, systemName + ".system.json#");
            }
            if (shared.Count == 0) throw new JsonException("Empty design system.");
        }
        if (components.Count > 32) throw new JsonException("Expected at most 32 components.");
        foreach (var (name, component) in components)
        {
            if (!Key().IsMatch(name) || component == null || component.Variants?.Count > 16)
                throw new JsonException("Expected a named component with up to 16 variants.");
            void Validate(CardStyle? style)
            {
                if (style == null) throw new JsonException("Expected a card style.");
                foreach (var token in new[] { style.Padding, style.Gap, style.Radius, style.Background,
                    style.TitleColor, style.TitleType, style.BodyColor, style.BodyType })
                    if (token != null) Name(token, name);
            }
            Validate(component.Defaults);
            foreach (var (key, style) in component.Variants ?? [])
            {
                if (!Key().IsMatch(key)) throw new JsonException("Expected a simple variant key.");
                Validate(style);
            }
        }
        var tree = Read(root, "", components, shared, ref count);
        if (components.Count != 0 && tree.Key == "components") throw new JsonException("Reserved root key: components.");
        return new(theme, canvas[0].GetInt32(), canvas[1].GetInt32(), tree, components, systemName);
    }

    private static void Fields(JsonElement obj, string at, params string[] allowed)
    {
        if (obj.ValueKind != JsonValueKind.Object) throw new JsonException($"Expected an object at {at}.");
        foreach (var p in obj.EnumerateObject())
            if (!allowed.Contains(p.Name))
                throw new JsonException($"Unknown {at}/{p.Name[..Math.Min(p.Name.Length, 64)]}; expected {string.Join(", ", allowed)}.");
    }

    private static string String(JsonElement obj, string key, string at)
    {
        if (!obj.TryGetProperty(key, out var value) || value.ValueKind != JsonValueKind.String ||
            value.GetString() is not { Length: <= 2048 } text) throw new JsonException($"Expected a string up to 2048 characters at {at}/{key}.");
        return text;
    }

    private static string? Ref(JsonElement obj, string key, string at) =>
        obj.TryGetProperty(key, out _) ? Name(String(obj, key, at), at + "/" + key) : null;

    private static Element Read(JsonElement obj, string at, Dictionary<string, Component> components,
        Dictionary<string, string> libraries, ref int count)
    {
        if (++count > 128 || obj.ValueKind != JsonValueKind.Object) throw new JsonException($"Expected at most 128 element objects at {at}.");
        var kinds = DesignSchema.Slots.Keys;
        var tags = kinds.Where(k => obj.TryGetProperty(k, out _)).ToArray();
        if (tags.Length != 1) throw new JsonException($"{at}: expected exactly one of {string.Join(", ", kinds)}.");
        var tag = tags[0];
        var key = String(obj, tag, at);
        if (!Key().IsMatch(key)) throw new JsonException($"Invalid key at {at}/{tag}.");
        string[] common = at == "" ? ["version", "theme", "canvas", "state", "components", "system"] : ["state"];
        Fields(obj, at, [.. common, tag, .. DesignSchema.Slots[tag]]);
        var state = Ref(obj, "state", at) ?? "default";
        if (!Key().IsMatch(state)) throw new JsonException($"{at}/state: expected a simple key.");
        if (tag == "text")
        {
            return new(key, ElementKind.Text, at, [], String(obj, "value", at), Ref(obj, "type", at), Ref(obj, "color", at), State: state);
        }
        if (tag == "image")
        {
            return new(key, ElementKind.Image, at + "/asset", [], Ref(obj, "asset", at) ?? throw new JsonException($"{at}: missing asset"), State: state);
        }
        var children = new List<Element>();
        var use = Ref(obj, "use", at);
        var choice = Ref(obj, "variant", at);
        CardStyle? defaults = null, variant = null;
        var origins = new Dictionary<string, string>();
        string? Style(Dictionary<string, string> map, string field, string? local, string? selected, string? shared, string? slot = null)
        {
            if (local != null) return local;
            if (selected == null && shared == null) return null;
            var group = selected != null ? $"variants/{choice}" : "defaults";
            var name = slot == null ? field : slot + char.ToUpperInvariant(field[0]) + field[1..];
            map[field] = $"{libraries.GetValueOrDefault(use!)}/components/{use}/{group}/{name}";
            return selected ?? shared;
        }
        if (tag == "card")
        {
            if (use != null)
            {
                if (!components.TryGetValue(use, out var definition)) throw new JsonException($"Unknown component {use}.");
                defaults = definition.Defaults;
                if (choice != null && definition.Variants?.TryGetValue(choice, out variant) != true)
                    throw new JsonException($"Unknown variant {choice}.");
            }
            else if (choice != null) throw new JsonException("variant requires use.");
            if (Ref(obj, "icon", at) is { } icon) children.Add(new("icon", ElementKind.Image, at + "/icon", [], icon, State: state));
            foreach (var slot in new[] { "title", "body" })
            {
                var location = at + "/" + slot;
                if (!obj.TryGetProperty(slot, out var child))
                {
                    if (slot == "title") throw new JsonException($"Missing {location}.");
                    continue;
                }
                if (child.ValueKind == JsonValueKind.String)
                    children.Add(new(slot, ElementKind.Text, location, [], String(obj, slot, at), State: state));
                else
                {
                    Fields(child, location, "text", "type", "color");
                    children.Add(new(slot, ElementKind.Text, location, [], String(child, "text", location),
                        Ref(child, "type", location), Ref(child, "color", location), State: state));
                }
            }
            for (int i = 0; i < children.Count; i++)
            {
                var child = children[i];
                var title = child.Key == "title";
                var fields = new Dictionary<string, string>();
                if (child.Kind == ElementKind.Text)
                    children[i] = child with
                    {
                        Type = Style(fields, "type", child.Type, title ? variant?.TitleType : variant?.BodyType,
                            title ? defaults?.TitleType : defaults?.BodyType, child.Key),
                        Color = Style(fields, "color", child.Color, title ? variant?.TitleColor : variant?.BodyColor,
                            title ? defaults?.TitleColor : defaults?.BodyColor, child.Key),
                        Origins = fields
                    };
            }
            count += children.Count;
            if (count > 128) throw new JsonException("Expansion exceeds 128 elements.");
        }
        else
        {
            if (!obj.TryGetProperty("children", out var items) || items.ValueKind != JsonValueKind.Array || items.GetArrayLength() == 0)
                throw new JsonException($"{at}/children: expected nonempty array.");
            foreach (var item in items.EnumerateArray())
            {
                var child = Read(item, $"{at}/children/{children.Count}", components, libraries, ref count);
                if (children.Any(c => c.Key == child.Key)) throw new JsonException($"Duplicate key {child.Key} at {at}.");
                children.Add(child);
            }
        }
        var kind = tag switch { "row" => ElementKind.Row, "column" => ElementKind.Column, _ => ElementKind.Card };
        return new(key, kind, at, [.. children],
            Padding: Style(origins, "padding", Ref(obj, "padding", at), variant?.Padding, defaults?.Padding),
            Gap: Style(origins, "gap", Ref(obj, "gap", at), variant?.Gap, defaults?.Gap),
            Radius: Style(origins, "radius", Ref(obj, "radius", at), variant?.Radius, defaults?.Radius),
            Background: Style(origins, "background", Ref(obj, "background", at), variant?.Background, defaults?.Background),
            State: state, Component: use, Origins: origins);
    }

    public byte[] Edit(byte[] source, Design design, IReadOnlyList<DesignEdit> edits)
    {
        if (edits.Count is < 1 or > 32) throw new JsonException("Expected 1..32 edits.");
        var replacements = new Dictionary<string, byte[]>();
        var targets = new HashSet<string>();
        var additions = new Dictionary<string, byte[]>();
        using var original = JsonDocument.Parse(source);
        foreach (var edit in edits)
        {
            if (edit is null || edit.Set is null) throw new JsonException("Missing edit.");
            if (!targets.Add(edit.Target)) throw new JsonException($"Duplicate edit at {edit.Target}.");
            var path = Name(edit.Target, "target").Split('.');
            if (edit.Set.Defaults is { } style)
            {
                if (path.Length != 2 || path[0] != "components" || edit.Set != new ChangeSet(Defaults: style) ||
                    !original.RootElement.TryGetProperty("components", out var components) || !components.TryGetProperty(path[1], out _))
                    throw new JsonException("Set defaults at components.NAME.");
                replacements.Add($"/components/{path[1]}/defaults", JsonSerializer.SerializeToUtf8Bytes(style, Strict));
                continue;
            }
            var node = design.Root;
            if (path[0] != node.Key) throw new JsonException($"Expected root {node.Key}.");
            foreach (var part in path.Skip(1))
                node = node.Children.SingleOrDefault(c => c.Key == part) ??
                    throw new JsonException($"Unknown {part}; available: {string.Join(", ", node.Children.Select(c => c.Key))}.");
            var set = edit.Set;
            var location = node.Location;
            object value;
            if (node.Kind == ElementKind.Image && set.Asset != null && set == new ChangeSet(Asset: set.Asset))
                value = set.Asset;
            else if (node.Kind == ElementKind.Text && set.Asset == null && set != new ChangeSet() &&
                !(set.Inherit && (set.Color != null || set.Type != null)))
            {
                var compact = location.EndsWith("/title", StringComparison.Ordinal) || location.EndsWith("/body", StringComparison.Ordinal);
                var text = set.Text ?? node.Value!;
                var existing = original.RootElement;
                foreach (var segment in location.Split('/').Skip(1))
                    existing = existing.ValueKind == JsonValueKind.Array ? existing[int.Parse(segment)] : existing.GetProperty(segment);
                if (compact && existing.ValueKind == JsonValueKind.Object && !set.Inherit)
                {
                    var added = new Dictionary<string, string>();
                    foreach (var (field, replacement) in new[] { ("text", set.Text), ("type", set.Type), ("color", set.Color) })
                    {
                        if (replacement == null) continue;
                        if (existing.TryGetProperty(field, out _))
                            replacements.Add(location + "/" + field, JsonSerializer.SerializeToUtf8Bytes(replacement));
                        else added.Add(field, replacement);
                    }
                    if (added.Count > 0) additions.Add(location, Encoding.UTF8.GetBytes("," + JsonSerializer.Serialize(added)[1..^1]));
                    continue;
                }
                if (!compact)
                {
                    if (set.Inherit || set.Type != null || set.Color != null) throw new JsonException("Standalone text edits support text only.");
                    location += "/value";
                    value = text;
                }
                else if (set.Inherit && set.Text == null)
                {
                    replacements.Add(location, Encoding.UTF8.GetBytes(existing.ValueKind == JsonValueKind.Object
                        ? existing.GetProperty("text").GetRawText() : existing.GetRawText()));
                    continue;
                }
                else value = set.Inherit || set.Type == null && set.Color == null
                    ? text : new { text, type = set.Type, color = set.Color };
            }
            else throw new JsonException($"Unsupported edit at {edit.Target}; set text or asset on a matching slot.");
            if (!replacements.TryAdd(location, JsonSerializer.SerializeToUtf8Bytes(value, Strict)))
                throw new JsonException($"Duplicate edit at {edit.Target}.");
        }

        return ReplaceValues(source, replacements, additions);
    }

    // Replace value tokens only. Escapes, whitespace and property order elsewhere survive.
    internal static byte[] ReplaceValues(byte[] source, Dictionary<string, byte[]> replacements, Dictionary<string, byte[]> additions)
    {
        var spans = new List<(int Start, int End, byte[] Value)>();
        var reader = new Utf8JsonReader(source);
        reader.Read();
        Scan(ref reader, "");
        if (spans.Count != replacements.Count + additions.Count) throw new JsonException("Incomplete source mapping.");
        using var buffer = new MemoryStream();
        var offset = 0;
        foreach (var (start, end, value) in spans)
        {
            buffer.Write(source, offset, start - offset);
            buffer.Write(value);
            offset = end;
        }
        buffer.Write(source, offset, source.Length - offset);
        return buffer.ToArray();

        void Scan(ref Utf8JsonReader r, string pointer)
        {
            if (replacements.TryGetValue(pointer, out var bytes))
            {
                var start = (int)r.TokenStartIndex;
                r.Skip();
                spans.Add((start, (int)r.BytesConsumed, bytes));
            }
            else if (r.TokenType == JsonTokenType.StartObject)
            {
                while (r.Read() && r.TokenType != JsonTokenType.EndObject)
                {
                    var name = r.GetString();
                    r.Read();
                    Scan(ref r, pointer + "/" + name);
                }
                if (additions.TryGetValue(pointer, out var extra))
                    spans.Add(((int)r.TokenStartIndex, (int)r.TokenStartIndex, extra));
            }
            else if (r.TokenType == JsonTokenType.StartArray)
            {
                var i = 0;
                while (r.Read() && r.TokenType != JsonTokenType.EndArray) Scan(ref r, $"{pointer}/{i++}");
            }
        }
    }
}
