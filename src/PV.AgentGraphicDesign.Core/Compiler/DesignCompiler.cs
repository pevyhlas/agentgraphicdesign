using System.Security.Cryptography;
using System.Text;
using PV.AgentGraphicDesign.Core.Authoring;
using PV.AgentGraphicDesign.Core.Documents;
using PV.AgentGraphicDesign.Core.Documents.Nodes;
using PV.AgentGraphicDesign.Core.Language;
using PV.AgentGraphicDesign.Core.Layout;
using PV.AgentGraphicDesign.Core.Ordering;
using PV.AgentGraphicDesign.Core.Validation;

namespace PV.AgentGraphicDesign.Core.Compiler;

public sealed record Box(double X, double Y, double Width, double Height);
public sealed record Binding(string Target, string Source, Guid Id, string Kind, Box Bounds,
    string[] Uses, string? Value, string State, IReadOnlyDictionary<string, object> Effective, Guid? BackgroundId)
{
    // Explicit overrides can supply a value even when there is no policy to check it against.
    internal string[] CheckedRoles { get; init; } = [];
}
public sealed record Finding(string Target, string Rule, string Expected, string Actual,
    string Source, bool Incomplete = false, string? Exception = null, string? Case = null);
public sealed record Compilation(Document Document, Binding[] Map, List<Finding> Findings);

/// <summary>Pure lowering. Reuse is scoped to one fixed bundled-font policy.</summary>
public sealed class DesignCompiler(ITextMeasurer measurer, DesignReuse? reuse = null)
{
    private readonly Dictionary<(Typeface, string), TextMeasurement> _metrics = [];
    public int ReusedMeasurements { get; private set; }
    public int ReusedLayouts { get; private set; }
    internal int ReusedEvaluations { get; set; }

    internal static DocumentEngineException Invalid(string message) => new(EngineErrors.InvalidArguments, message);
    internal static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static Guid Identity(string path) => new(SHA256.HashData(Encoding.UTF8.GetBytes("agd:1:" + path)).AsSpan(0, 16));

    public Compilation Compile(Design design, Theme theme, IReadOnlyDictionary<string, LinkedPng> images,
        CancellationToken ct = default)
    {
        if (theme.Version != 1 || theme.Name != design.Theme) throw Invalid("Theme name or version mismatch.");
        if (theme.Type.Count + theme.Spacing.Count + theme.Colors.Count + theme.Roles.Count > 512 ||
            theme.Spacing.Values.Any(v => v is < 0 or > 1024) ||
            theme.Type.Values.Any(t => t is null || string.IsNullOrWhiteSpace(t.Family) || t.Family.Length > 128 ||
                t.Size is < 1 or > 512 || t.Weight is < 1 or > 1000 || t.LineHeight is < 1 or > 4) ||
            theme.Roles.Values.Any(r => r is null))
            throw Invalid("Expected bounded theme tokens, positive type sizes and valid roles.");
        var colors = new Dictionary<string, string>(StringComparer.Ordinal);
        var aliases = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var name in theme.Colors.Keys.Order(StringComparer.Ordinal))
        {
            var seen = new HashSet<string>();
            var key = name;
            while (true)
            {
                if (!seen.Add(key) || !theme.Colors.TryGetValue(key, out var value) || value is null)
                    throw Invalid($"Unknown or cyclic color {name}.");
                if (value.StartsWith('{') && value.EndsWith('}')) { key = value[1..^1]; continue; }
                if (value.Length != 7 || value[0] != '#' || !value.Skip(1).All(char.IsAsciiHexDigit))
                    throw Invalid($"Expected #RRGGBB at {name}.");
                colors.Add(name, value);
                aliases.Add(name, seen.Where(s => s != name).Order(StringComparer.Ordinal).ToArray());
                break;
            }
        }
        static bool BaseRole(string name) => name is "row" or "column" or "card" or "card.title" or "card.body" or "text";
        var states = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (name, role) in theme.Roles)
        {
            if (!BaseRole(name))
            {
                var separator = name.LastIndexOf('.');
                if (separator <= 0 || !BaseRole(name[..separator]) || !JsonSyntax.Key().IsMatch(name[(separator + 1)..]))
                    throw Invalid($"Unknown role at roles.{name}. Use row, column, card, card.title, card.body or text with an optional state.");
                states.Add(name[(separator + 1)..]);
            }
            if (role.Type != null && !theme.Type.ContainsKey(role.Type) ||
                role.Color != null && !colors.ContainsKey(role.Color) ||
                role.Background != null && !colors.ContainsKey(role.Background) ||
                new[] { role.Gap, role.Padding, role.Radius }.Any(v => v != null && !theme.Spacing.ContainsKey(v)))
                throw Invalid($"Unresolved or mistyped token at roles.{name}.");
        }

        void CheckStyle(CardStyle style, string location)
        {
            void Require(string? token, string field, Func<string, bool> exists)
            {
                if (token != null && !exists(token)) throw Invalid($"{location}/{field}: unresolved or mistyped token {token}.");
            }
            Require(style.Gap, "gap", theme.Spacing.ContainsKey);
            Require(style.Padding, "padding", theme.Spacing.ContainsKey);
            Require(style.Radius, "radius", theme.Spacing.ContainsKey);
            Require(style.Background, "background", colors.ContainsKey);
            Require(style.TitleColor, "titleColor", colors.ContainsKey);
            Require(style.BodyColor, "bodyColor", colors.ContainsKey);
            Require(style.TitleType, "titleType", theme.Type.ContainsKey);
            Require(style.BodyType, "bodyType", theme.Type.ContainsKey);
        }
        if (design.Components != null)
            foreach (var (key, component) in design.Components)
            {
                CheckStyle(component.Defaults, $"/components/{key}/defaults");
                foreach (var (variant, style) in component.Variants ?? [])
                    CheckStyle(style, $"/components/{key}/variants/{variant}");
            }
        var map = new List<Binding>();
        var findings = new List<Finding>();
        var doc = new Document
        {
            Name = design.Root.Key,
            Id = Identity("document:" + design.Root.Key),
            Canvas = new() { Width = design.Width, Height = design.Height },
            Root = new() { Id = Identity("canvas:" + design.Root.Key), Width = design.Width, Height = design.Height },
            Tokens = new()
            {
                Colors = colors,
                Typography = theme.Type.OrderBy(k => k.Key, StringComparer.Ordinal).ToDictionary(k => k.Key,
                    k => new TypographyToken
                    {
                        FontFamily = k.Value.Family,
                        FontWeight = k.Value.Weight,
                        FontSize = k.Value.Size,
                        LineHeight = k.Value.LineHeight ?? 1.3
                    })
            }
        };
        var embedded = 0L;
        var work = 0;
        var pixels = 0L;
        DocumentEngineException? layoutError = null;
        var ids = new HashSet<Guid> { doc.Id, doc.Root.Id };
        void Place(Element element, string path, string roleName, Box box, FrameNode parent, double originX, double originY)
        {
            ct.ThrowIfCancellationRequested();
            if (ids.Count >= 258 || path.Length > 256) throw Invalid($"{path}: expansion too large.");
            if (box.Width <= 0 || box.Height <= 0)
            {
                // Finish binding the tree. A missing token or invalid expansion must take
                // precedence over a reportable lack of space, including in later siblings.
                layoutError ??= new("DESIGN_LAYOUT", $"{path}: no layout space.") { Data = { ["source"] = element.Location } };
                box = box with { Width = Math.Max(1, box.Width), Height = Math.Max(1, box.Height) };
            }
            var id = Identity(path);
            if (!ids.Add(id)) throw Invalid($"Duplicate identity at {path}.");
            var stateRole = $"{roleName}.{element.State}";
            // card.title and card.body are slots, never state overrides of the container.
            var appliedRole = !BaseRole(stateRole) && theme.Roles.ContainsKey(stateRole) ? stateRole : roleName;
            var role = theme.Roles.GetValueOrDefault(appliedRole);
            var uses = new List<string>();
            var checkedRoles = new List<string>();
            if (element.Component != null) uses.Add("components." + element.Component);
            var effective = new Dictionary<string, object>();
            Guid? backgroundId = null;
            if (role != null) uses.Add(appliedRole);
            void Report(string rule, string expected, string actual, bool missing = false) =>
                findings.Add(new(path, rule, expected, actual, element.Location, missing));
            if (element.State != "default" && !states.Contains(element.State))
                Report("state", "declared theme state", element.State, true);
            string? Bind(string rule, string? specified, string? required)
            {
                var property = rule.Split('.')[0];
                var origin = element.Origins?.GetValueOrDefault(property);
                if (required != null) checkedRoles.Add(rule);
                if (specified != null && required != null && specified != required)
                    findings.Add(new(path, rule, required, specified, origin ?? element.Location + "/" + property));
                var name = specified ?? required;
                if (name != null)
                {
                    uses.Add(name);
                    effective[property] = new
                    {
                        token = name,
                        inherited = specified == null || origin != null,
                        source = origin ?? (specified == null ? null : element.Location + "/" + property),
                        value = property switch
                        {
                            "type" => theme.Type.TryGetValue(name, out var face) ? (object)(face with { LineHeight = face.LineHeight ?? 1.3 }) : null,
                            "color" or "background" => colors.GetValueOrDefault(name)?.ToUpperInvariant(),
                            _ => theme.Spacing.GetValueOrDefault(name)
                        }
                    };
                }
                return name;
            }
            int Space(string rule, string? specified, string? required)
            {
                var key = Bind(rule, specified, required);
                return key == null ? 0 : theme.Spacing.TryGetValue(key, out var size) ? size : throw Invalid($"{path}: unknown spacing {key}.");
            }
            Style? Paint(string? key)
            {
                if (key == null) return null;
                if (!colors.ContainsKey(key)) throw Invalid($"{path}: unknown color {key}.");
                uses.AddRange(aliases[key]);
                return new Style { Fill = new Fill { TokenRef = "{" + key + "}" } };
            }
            Node node;
            if (element.Kind == ElementKind.Text)
            {
                var type = Bind("type.role", element.Type, role?.Type);
                var ink = Bind("color.role", element.Color, role?.Color);
                if (type == null || !theme.Type.TryGetValue(type, out var face) || ink == null)
                    throw Invalid($"{path}: require valid type and color for {roleName}.");
                if (role?.Type == null || role.Color == null) Report("role", roleName, "missing policy", true);
                var fontChecked = false;
                var pitch = face.LineHeight ?? 1.3;
                double Width(string line)
                {
                    if ((work += line.Length + 1) > 2_000_000) throw Invalid("Text shaping budget exceeded.");
                    if (_metrics.TryGetValue((face, line), out var m)) ReusedMeasurements++;
                    else if (reuse?.Measurement(face, line) is { } cached)
                    {
                        m = cached;
                        ReusedMeasurements++;
                    }
                    else
                    {
                        m = measurer.Measure(new() { Text = line, FontFamily = face.Family, FontWeight = face.Weight, FontSize = face.Size }, ct);
                        if (m.Measured) reuse?.Measurement(face, line, m);
                        if (_metrics.Count < 4096) _metrics.Add((face, line), m);
                    }
                    if (!m.Measured) throw Invalid($"{path}: text measurement unavailable.");
                    if (!fontChecked)
                    {
                        if (!face.Family.Equals(m.ResolvedFamily, StringComparison.OrdinalIgnoreCase) || m.ResolvedWeight == null)
                            Report("font", face.Family, m.ResolvedFamily ?? "unresolved", true);
                        if (m.ResolvedWeight is int weight && weight != face.Weight)
                            Report("font.weight", face.Weight.ToString(), weight.ToString());
                        fontChecked = true;
                    }
                    return m.Width;
                }
                IReadOnlyList<string> lines;
                var previous = reuse?.Lines(face, element.Value!, box.Width);
                if (previous == null)
                {
                    var start = work;
                    lines = TextLayout.BreakLines(element.Value!, box.Width, Width);
                    reuse?.Lines(face, element.Value!, box.Width, new(lines, work - start));
                }
                else
                {
                    if ((work += previous.Charge) > 2_000_000) throw Invalid("Text shaping budget exceeded.");
                    lines = previous.Lines;
                    ReusedLayouts++;
                }
                var requiredHeight = TextLayout.BlockHeight(lines.Count, face.Size, pitch);
                var widest = lines.Select(Width).DefaultIfEmpty().Max();
                for (var line = 0; line < lines.Count; line++)
                {
                    if (string.IsNullOrWhiteSpace(lines[line])) continue;
                    var outline = (measurer as IInkMeasurer)?.MeasureInk(new()
                    {
                        Text = lines[line],
                        FontFamily = face.Family,
                        FontWeight = face.Weight,
                        FontSize = face.Size
                    }, ct);
                    if (outline is not { } extents || extents.MissingGlyph)
                    {
                        Report("glyph", "all outlines", "unavailable glyph", true);
                        break;
                    }
                    var offset = line * TextLayout.LinePitch(face.Size, pitch);
                    if (extents.Left < -.01 || extents.Right > box.Width + .01 ||
                        offset + extents.Top < -.01 || offset + extents.Bottom > box.Height + .01)
                    {
                        Report("ink", "inside allocated bounds", $"line {line + 1} extends outside");
                        break;
                    }
                }
                if (requiredHeight > box.Height || widest > box.Width + .01)
                    Report("overflow", "fits allocated bounds", $"{lines.Count} lines");
                box = box with { Height = requiredHeight };
                node = new TextNode
                {
                    Text = element.Value!,
                    MaxWidth = box.Width,
                    TypographyTokenRef = type,
                    Style = Paint(ink),
                    FontSize = face.Size,
                    FontFamily = face.Family,
                    FontWeight = face.Weight,
                    LineHeight = pitch
                };
            }
            else if (element.Kind == ElementKind.Image)
            {
                if (!images.TryGetValue(element.Value!, out var image)) throw Invalid($"{path}: missing {element.Value}.");
                uses.Add(element.Value!);
                if ((pixels += (long)image.Width * image.Height) > 8_388_608) throw Invalid("Expanded image pixel limit exceeded.");
                var embeddedImage = image.Embed(id);
                if ((embedded += embeddedImage.Src.Length) > 8_388_608) throw Invalid("Embedded image limit exceeded.");
                var scale = Math.Min(box.Width / image.Width, box.Height / image.Height);
                embeddedImage.Width = image.Width * scale;
                embeddedImage.Height = image.Height * scale;
                box = new(box.X + (box.Width - embeddedImage.Width) / 2, box.Y + (box.Height - embeddedImage.Height) / 2,
                    embeddedImage.Width, embeddedImage.Height);
                node = embeddedImage;
            }
            else
            {
                if (role == null) Report("role", roleName, "missing policy", true);
                var frame = new FrameNode { Width = box.Width, Height = box.Height };
                node = frame;
                var background = Bind("background.role", element.Background, role?.Background);
                var radius = Space("radius.role", element.Radius, role?.Radius);
                if (background != null)
                {
                    backgroundId = Identity(path + ":background");
                    if (!ids.Add(backgroundId.Value)) throw Invalid($"Duplicate background at {path}.");
                    frame.Children.Add(new RectangleNode
                    {
                        Id = backgroundId.Value,
                        Width = box.Width,
                        Height = box.Height,
                        Style = Paint(background),
                        CornerRadius = radius,
                        Name = path + ":background"
                    });
                }
                else if (radius != 0) throw Invalid($"{path}: radius requires a background.");
                else if (element.Kind == ElementKind.Card) Report("background.role", "card background", "missing", true);
                var pad = Space("padding.role", element.Padding, role?.Padding);
                var gap = Space("gap.role", element.Gap, role?.Gap);
                var horizontal = element.Kind == ElementKind.Row;
                var n = element.Children.Length;
                var w = box.Width - 2 * pad;
                var h = box.Height - 2 * pad;
                if (horizontal) w = (w - (n - 1) * gap) / n;
                else h = (h - (n - 1) * gap) / n;
                var cardY = box.Y + pad;
                for (var i = 0; i < n; i++)
                {
                    var child = element.Children[i];
                    var slot = element.Kind == ElementKind.Card ? "card." + child.Key : child.Kind.ToString().ToLowerInvariant();
                    var area = new Box(box.X + pad + (horizontal ? i * (w + gap) : 0),
                        box.Y + pad + (horizontal ? 0 : i * (h + gap)), w, h);
                    if (element.Kind == ElementKind.Card && child.Kind == ElementKind.Text)
                        area = area with { Y = cardY, Height = Math.Max(1, box.Y + box.Height - pad - cardY) };
                    Place(child, path + "." + child.Key, slot, area, frame, box.X, box.Y);
                    if (element.Kind == ElementKind.Card)
                        cardY = area.Y + (child.Kind == ElementKind.Text ? map[^1].Bounds.Height : area.Height) + gap;
                }
            }
            node.Name = path;
            node.Id = id;
            node.Transform = new() { X = box.X - originX, Y = box.Y - originY };
            node.Order = FractionalIndex.Between(parent.Children.LastOrDefault()?.Order, null);
            parent.Children.Add(node);
            map.Add(new(path, element.Location, id, element.Kind.ToString(), box, [.. uses], element.Value, element.State, effective, backgroundId)
            {
                CheckedRoles = [.. checkedRoles]
            });
        }
        Place(design.Root, design.Root.Key, design.Root.Kind.ToString().ToLowerInvariant(), new(0, 0, design.Width, design.Height), doc.Root, 0, 0);
        AuthoringBounds.Check(doc.Root);
        var validation = DocumentValidator.Validate(doc);
        if (!validation.IsValid) throw Invalid(validation.Errors[0].Message);
        if (layoutError != null) throw layoutError;
        return new(doc, [.. map.OrderBy(m => m.Target, StringComparer.Ordinal)], findings);
    }
}
