using System.Text.Json.Nodes;

namespace PV.AgentGraphicDesign.Core.Language;

/// <summary>Structural signatures shared by the reader and the installed editor schema.</summary>
public static class DesignSchema
{
    internal const string Segment = "[A-Za-z_][A-Za-z0-9_-]{0,63}";
    internal static readonly Dictionary<string, string[]> Slots = new()
    {
        ["row"] = ["children", "gap", "padding", "background"],
        ["column"] = ["children", "gap", "padding", "background"],
        ["card"] = ["title", "body", "icon", "padding", "gap", "radius", "background"],
        ["text"] = ["value", "type", "color"],
        ["image"] = ["asset"]
    };

    public static JsonObject Create()
    {
        static JsonObject Field(string name) => name switch
        {
            "version" => new() { ["const"] = 1 },
            "canvas" => new()
            {
                ["type"] = "array",
                ["minItems"] = 2,
                ["maxItems"] = 2,
                ["items"] = new JsonObject { ["type"] = "integer", ["minimum"] = 1, ["maximum"] = 4096 }
            },
            "value" => new() { ["type"] = "string", ["maxLength"] = 2048 },
            "title" or "body" => new()
            {
                ["oneOf"] = new JsonArray(Field("value"), new JsonObject
                {
                    ["type"] = "object",
                    ["required"] = new JsonArray("text"),
                    ["additionalProperties"] = false,
                    ["properties"] = new JsonObject { ["text"] = Field("value"), ["type"] = Field("type"), ["color"] = Field("color") }
                })
            },
            "children" => new()
            {
                ["type"] = "array",
                ["minItems"] = 1,
                ["maxItems"] = 127,
                ["items"] = new JsonObject { ["$ref"] = "#/$defs/element" }
            },
            "theme" or "state" => new() { ["type"] = "string", ["pattern"] = $"^{Segment}$" },
            _ => new() { ["type"] = "string", ["maxLength"] = 256, ["pattern"] = $"^{Segment}(\\.{Segment})*$" }
        };
        static JsonObject Element(bool root)
        {
            var alternatives = new JsonArray();
            foreach (var (tag, fields) in Slots)
            {
                var required = new JsonArray(tag, fields[0]);
                var properties = new JsonObject { [tag] = Field("state"), ["state"] = Field("state") };
                foreach (var field in fields) properties[field] = Field(field);
                if (root)
                    foreach (var name in new[] { "version", "theme", "canvas" })
                    {
                        properties[name] = Field(name);
                        required.Add(name);
                    }
                alternatives.Add(new JsonObject
                {
                    ["type"] = "object",
                    ["required"] = required,
                    ["additionalProperties"] = false,
                    ["properties"] = properties
                });
            }
            return new() { ["oneOf"] = alternatives };
        }
        var schema = Element(true);
        schema["$schema"] = "https://json-schema.org/draft/2020-12/schema";
        schema["$defs"] = new JsonObject { ["element"] = Element(false) };
        return schema;
    }
}
