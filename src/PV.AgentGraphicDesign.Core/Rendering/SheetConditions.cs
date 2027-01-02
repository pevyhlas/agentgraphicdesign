using System.Text.Json;

namespace PV.AgentGraphicDesign.Core.Rendering;

/// <summary>Shared, bounded expansion of the public matrix shorthand.</summary>
internal static class SheetConditions
{
    internal static SheetCondition[]? Expand(int references, JsonElement[]? conditions,
        JsonElement[]? sizes, string?[]? backgrounds, int? zoom, Action? onPair = null)
    {
        var shorthand = sizes is not null || backgrounds is not null || zoom is not null;
        if (conditions is null && !shorthand)
            return null;
        if (conditions is not null && shorthand)
            throw Invalid("Conditions cannot be combined with sizes, backgrounds or zoom");
        if (conditions is { Length: 0 } || sizes is { Length: 0 } || backgrounds is { Length: 0 })
            throw Invalid("Sheet lists cannot be empty");
        if (references > MatrixSheet.MaxReferences ||
            conditions?.Length > MatrixSheet.MaxConditions || sizes?.Length > MatrixSheet.MaxConditions ||
            backgrounds?.Length > MatrixSheet.MaxConditions)
            throw Limit();
        var count = conditions?.Length ?? (sizes?.Length ?? 1) * (backgrounds?.Length ?? 1);
        if (count > MatrixSheet.MaxConditions)
            throw Limit();
        MatrixSheet.CheckCells(references * count);
        if (conditions is not null)
            return conditions.Select(Parse).ToArray();

        var result = new SheetCondition[count];
        var index = 0;
        foreach (var size in sizes ?? [JsonSerializer.SerializeToElement("fit")])
        {
            var view = Size(size);
            foreach (var ground in backgrounds ?? [null])
            {
                onPair?.Invoke();
                result[index++] = view with { Background = ground, Zoom = zoom ?? 1 };
            }
        }
        return result;
    }

    private static SheetCondition Parse(JsonElement condition)
    {
        if (condition.ValueKind != JsonValueKind.Object || !condition.TryGetProperty("size", out var size))
            throw Invalid("Each condition needs a size");
        var view = Size(size);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in condition.EnumerateObject())
        {
            if (!seen.Add(field.Name))
                throw Invalid("Duplicate condition field");
            var value = field.Value;
            view = field.Name switch
            {
                "size" => view,
                "background" when value.ValueKind is JsonValueKind.String or JsonValueKind.Null =>
                    view with { Background = value.GetString() },
                "zoom" when value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var zoom) =>
                    view with { Zoom = zoom },
                "label" when value.ValueKind == JsonValueKind.String => view with { Label = value.GetString() },
                _ => throw Invalid("Invalid condition field")
            };
        }
        return view;
    }

    private static SheetCondition Size(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String when value.ValueEquals("native") => new(SheetSize.Native),
        JsonValueKind.String when value.ValueEquals("fit") => new(SheetSize.Fit),
        JsonValueKind.Number when value.TryGetInt32(out var edge) => new(SheetSize.Edge, edge),
        _ => throw Invalid("Size must be native, fit or an integer edge")
    };

    internal static DocumentEngineException Invalid(string message) => new(EngineErrors.InvalidArguments, message);
    internal static DocumentEngineException Limit() => new(EngineErrors.ResourceLimit,
        "At most 64 references and 32 conditions per matrix");
}
