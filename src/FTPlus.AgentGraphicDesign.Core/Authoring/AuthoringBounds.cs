using System.Buffers;
using System.Runtime.InteropServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using FTPlus.AgentGraphicDesign.Core.Documents.Nodes;
using FTPlus.AgentGraphicDesign.Core.Export;
using FTPlus.AgentGraphicDesign.Core.Persistence;
using FTPlus.AgentGraphicDesign.Core.Serialization;

namespace FTPlus.AgentGraphicDesign.Core.Authoring;

/// <summary>Preflight a stable, caller-owned node graph before making a snapshot.</summary>
internal static class AuthoringBounds
{
    private const int MaxExtensionTokens = 65_536;
    private const int MaxBytes = (int)FileDocumentStore.DefaultMaxDocumentBytes;
    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Indented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    // Measure the indented wire shape (including escaping and array indentation) without
    // first creating the serializer's DOM. The canonical pass handles unknown discriminators.
    private static readonly JsonSerializerOptions MeasureOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new FixedPrecisionDoubleConverter() }
    };

    internal static void Check(Node root)
    {
        ArgumentNullException.ThrowIfNull(root);
        var seen = new HashSet<Node>(ReferenceEqualityComparer.Instance);
        long text = 0, paths = 0, points = 0, stops = 0, dashes = 0;
        int remaining = MaxBytes, tokens = MaxExtensionTokens;
        Visit(root, 1);
        using var writer = new Utf8JsonWriter(new BoundedBuffer(null), WriterOptions);
        JsonSerializer.Serialize(writer, root, MeasureOptions);

        void Charge(int length)
        {
            if (length > remaining)
                throw Limit();
            remaining -= length;
        }

        void ChargeString(string? value, int maximum)
        {
            if (value is null)
                return;
            if (value.Length > maximum)
                throw Limit();
            Charge(value.Length);
        }

        void Extensions(Dictionary<string, JsonElement>? data)
        {
            if (data is null)
                return;
            foreach (var (key, value) in data)
            {
                if (key.Length > DocumentLimits.MaxExtensionPropertyNameLength)
                    throw Limit();
                Charge(key.Length);
                // Charge every use, even for the same JsonElement or dictionary. Raw spans
                // expose the length without allocating a string or expanding an array.
                var raw = JsonMarshal.GetRawUtf8Value(value);
                Charge(raw.Length);
                var reader = new Utf8JsonReader(raw);
                while (reader.Read())
                {
                    if (--tokens < 0 || reader.ValueSpan.Length > DocumentLimits.MaxExtensionStringLength)
                        throw Limit();
                }
            }
        }

        void Visit(Node node, int depth)
        {
            if (depth > DesignComponent.MaxDepth || seen.Count >= DesignComponent.MaxNodes)
                throw Limit();
            if (node is null || !seen.Add(node))
                throw new DocumentEngineException(EngineErrors.InvalidProperty, "Expected a tree of distinct non-null nodes.");
            ChargeString(node.Order, DocumentLimits.MaxNodeOrderLength);
            ChargeString(node.Name, DocumentLimits.MaxNameLength);
            Extensions(node.ExtensionData);
            Extensions(node.Transform?.ExtensionData);
            if (node.Style is { } style)
            {
                ChargeString(style.BlendMode, DocumentLimits.MaxStyleStringLength);
                ChargeString(style.FillRule, DocumentLimits.MaxStyleStringLength);
                ChargeString(style.Fill?.Color, DocumentLimits.MaxColorLength);
                ChargeString(style.Fill?.TokenRef, DocumentLimits.MaxTokenReferenceLength);
                ChargeString(style.Stroke?.Color, DocumentLimits.MaxColorLength);
                ChargeString(style.Stroke?.TokenRef, DocumentLimits.MaxTokenReferenceLength);
                Extensions(style.ExtensionData);
                Extensions(style.Fill?.ExtensionData);
                Extensions(style.Stroke?.ExtensionData);
                if ((dashes += style.Stroke?.DashArray?.Length ?? 0) > SvgExportAdapter.MaxDashEntries)
                    throw Limit();
                if (style.Fill?.Gradient is { } gradient)
                {
                    if ((stops += gradient.Stops.Count) > SvgExportAdapter.MaxGradientStops)
                        throw Limit();
                    foreach (var stop in gradient.Stops)
                        ChargeString(stop.Color, DocumentLimits.MaxColorLength);
                }
            }
            switch (node)
            {
                case TextNode label:
                    if ((text += label.Text.Length) > SvgExportAdapter.MaxTotalTextCharacters)
                        throw Limit();
                    ChargeString(label.Text, DocumentLimits.MaxTextLength);
                    ChargeString(label.FontFamily, DocumentLimits.MaxFontFamilyLength);
                    ChargeString(label.TextAlign, DocumentLimits.MaxStyleStringLength);
                    ChargeString(label.VerticalAlign, DocumentLimits.MaxStyleStringLength);
                    ChargeString(label.TypographyTokenRef, DocumentLimits.MaxTokenReferenceLength);
                    break;
                case PathNode path:
                    if ((paths += path.D.Length) > SvgExportAdapter.MaxTotalPathDataCharacters)
                        throw Limit();
                    ChargeString(path.D, DocumentLimits.MaxPathDataLength);
                    break;
                case PolygonNode polygon:
                    if ((points += polygon.Points.Count) > SvgExportAdapter.MaxTotalPolygonPoints)
                        throw Limit();
                    break;
                case ImageNode image:
                    ChargeString(image.Src, DocumentLimits.MaxImageSourceLength);
                    break;
                case UnknownNode unknown:
                    ChargeString(unknown.OriginalType, DocumentLimits.MaxNameLength);
                    ChargeString(unknown.SourceDiscriminator, DocumentLimits.MaxNameLength);
                    break;
                case IContainerNode container when node is GroupNode or FrameNode:
                    foreach (var child in container.Children)
                        Visit(child, depth + 1);
                    break;
                case RectangleNode or EllipseNode or LineNode:
                    break;
                default:
                    throw new DocumentEngineException(EngineErrors.InvalidNodeType, "Unregistered component node type.");
            }
        }
    }

    internal static ReadOnlyMemory<byte> CaptureChecked(Node root)
    {
        var output = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(new BoundedBuffer(output), WriterOptions))
            DocumentSerializer.SerializeNode(root).WriteTo(writer);
        return output.WrittenMemory;
    }

    // Utf8JsonWriter asks for worst-case escape space. Limit what is committed, not its
    // size hint; one bounded scratch segment is reused and the sizing pass retains no data.
    private sealed class BoundedBuffer(ArrayBufferWriter<byte>? output) : IBufferWriter<byte>
    {
        private byte[] _segment = new byte[4096];
        private int _remaining = MaxBytes;

        public void Advance(int count)
        {
            if ((uint)count > _remaining)
                throw Limit();
            _remaining -= count;
            output?.Write(_segment.AsSpan(0, count));
        }

        public Memory<byte> GetMemory(int sizeHint = 0)
        {
            if (sizeHint > MaxBytes)
                throw Limit();
            if (sizeHint > _segment.Length)
                _segment = new byte[sizeHint];
            return _segment;
        }

        public Span<byte> GetSpan(int sizeHint = 0) => GetMemory(sizeHint).Span;
    }

    private static DocumentEngineException Limit() =>
        new(EngineErrors.ResourceLimit, "Authoring snapshot exceeds the tree, payload or serialized byte limit.");
}
