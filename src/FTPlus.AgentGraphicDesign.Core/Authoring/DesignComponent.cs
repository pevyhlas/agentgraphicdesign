using System.Security.Cryptography;
using System.Text.Json.Nodes;
using FTPlus.AgentGraphicDesign.Core.Documents;
using FTPlus.AgentGraphicDesign.Core.Documents.Nodes;
using FTPlus.AgentGraphicDesign.Core.Import;
using FTPlus.AgentGraphicDesign.Core.Ordering;
using FTPlus.AgentGraphicDesign.Core.Serialization;

namespace FTPlus.AgentGraphicDesign.Core.Authoring;

/// <summary>Overrides address the original template IDs, before instance IDs are assigned.</summary>
public sealed record ComponentOverride(string? Text = null, string? FillColor = null, bool? Visible = null);

/// <summary>A frozen vector subtree. Each expansion returns independently editable standard nodes.</summary>
public sealed class DesignComponent
{
    public const int MaxNodes = 4096;
    public const int MaxDepth = 24;
    public const int MaxImageCharacters = 8 * 1024 * 1024;
    public const int MaxImagePixels = 16_777_216;
    private readonly ReadOnlyMemory<byte> _template;

    public DesignComponent(Node template)
    {
        AuthoringBounds.Check(template);
        CheckComponent(template);
        DocumentLimits.ThrowIfPersistedStringsExceedLimits(new Document { Root = new FrameNode { Children = [template] } });
        _template = AuthoringBounds.CaptureChecked(template);
    }

    public Node Instantiate(Guid instanceId, string order = "a0",
        IReadOnlyDictionary<Guid, ComponentOverride>? overrides = null)
    {
        if (instanceId == Guid.Empty)
            throw new DocumentEngineException(EngineErrors.InvalidId, "A component instance needs a nonempty ID.");
        if (order is not { Length: <= DocumentLimits.MaxNodeOrderLength } || !FractionalIndex.IsValid(order))
            throw new DocumentEngineException(EngineErrors.InvalidProperty, "Invalid instance order.");
        var root = DocumentSerializer.DeserializeNode(JsonNode.Parse(_template.Span)!.AsObject(), "component", false);
        var applied = 0;
        var textBudget = DocumentLimits.MaxTextLength;
        Expand(root);
        if (applied != (overrides?.Count ?? 0))
            throw new DocumentEngineException(EngineErrors.NodeNotFound, "Unknown component override target.");
        root.Order = order;
        return root;

        void Expand(Node node)
        {
            if (overrides is not null && overrides.TryGetValue(node.Id, out var change))
            {
                Apply(node, change);
                applied++;
            }
            if (node is TextNode label && (textBudget -= label.Text.Length) < 0)
                throw new DocumentEngineException(EngineErrors.ResourceLimit, "Instance exceeds the text limit.");
            node.Id = node == root ? instanceId : ChildId(instanceId, node.Id);
            if (node is IContainerNode container)
                foreach (var child in container.Children)
                    Expand(child);
        }
    }

    private static void CheckComponent(Node template)
    {
        var ids = new HashSet<Guid>();
        long imageCharacters = 0, imagePixels = 0;
        Visit(template);

        void Visit(Node node)
        {
            if (node.Id == Guid.Empty || !ids.Add(node.Id))
                throw new DocumentEngineException(EngineErrors.InvalidId, "Component IDs must be unique and nonempty.");
            if (node is ImageNode image)
            {
                if ((imageCharacters += image.Src.Length) > MaxImageCharacters)
                    throw new DocumentEngineException(EngineErrors.ResourceLimit, "Component exceeds embedded image size limit.");
                if (!SvgResourcePolicy.TryDecodeDataImage(image.Src, out _, out var info, out _))
                    throw new DocumentEngineException(EngineErrors.InvalidProperty, "Components require embedded data images.");
                if ((imagePixels += (long)info.Width * info.Height) > MaxImagePixels)
                    throw new DocumentEngineException(EngineErrors.ResourceLimit, "Component exceeds decoded image pixel limit.");
            }
            if (node is not IContainerNode container)
                return;
            var orders = new HashSet<string>(StringComparer.Ordinal);
            foreach (var child in container.Children)
            {
                if (child is null || child.Order is not { Length: <= DocumentLimits.MaxNodeOrderLength }
                    || !FractionalIndex.IsValid(child.Order) || !orders.Add(child.Order))
                    throw new DocumentEngineException(EngineErrors.InvalidProperty, "Children need distinct valid sibling orders.");
                Visit(child);
            }
        }
    }

    private static Guid ChildId(Guid instance, Guid source)
    {
        Span<byte> pair = stackalloc byte[32];
        instance.TryWriteBytes(pair, bigEndian: true, out _);
        source.TryWriteBytes(pair[16..], bigEndian: true, out _);
        var hash = SHA256.HashData(pair);
        hash[6] = (byte)((hash[6] & 15) | 0x80); // RFC 9562 custom UUID (v8).
        hash[8] = (byte)((hash[8] & 63) | 0x80);
        return new Guid(hash.AsSpan(0, 16), bigEndian: true);
    }

    private static void Apply(Node node, ComponentOverride change)
    {
        if (change.Text is { } text)
        {
            if (node is not TextNode label || text.Length > DocumentLimits.MaxTextLength)
                throw new DocumentEngineException(EngineErrors.InvalidProperty, "Invalid component text override.");
            label.Text = text;
        }
        if (change.FillColor is { } color)
        {
            if (node is ImageNode or GroupNode or LineNode or UnknownNode || !DocumentLimits.IsValidColor(color))
                throw new DocumentEngineException(EngineErrors.InvalidProperty, "Invalid component fill override.");
            (node.Style ??= new Style()).Fill = new Fill { Color = color };
        }
        if (change.Visible is { } visible)
            node.Visible = visible;
    }
}
