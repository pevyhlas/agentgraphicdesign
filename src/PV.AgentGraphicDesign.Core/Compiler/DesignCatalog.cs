namespace PV.AgentGraphicDesign.Core.Compiler;

public static class DesignCatalog
{
    public static object Guide => new
    {
        skills = Skills,
        example = System.Text.Json.Nodes.JsonNode.Parse(Example),
        sprite = System.Text.Json.Nodes.JsonNode.Parse(Motion.MotionService.Example),
        artwork = System.Text.Json.Nodes.JsonNode.Parse(Motion.MotionService.Example)!["cels"]![0]!.DeepClone(),
        motion = "Create .art.json or .sprite.json with input, inspect, preview, onion with target clip.frame, edit with expected and input [{target:'cel.layer',layer:{...}}], export to a fresh directory. Reuse cel keys to link frames.",
        components = "Declare components:{notice:{defaults:{gap:'space.sm'},variants:{compact:{padding:'space.sm'}}}} on the root. Give cards use:'notice', optional variant:'compact'. Set defaults at components.notice to replace all defaults.",
        theme = System.Text.Json.Nodes.JsonNode.Parse(Night),
        signatures = Language.DesignSchema.Slots,
        limits = new { sourceBytes = 262144, elements = 128, edits = 32, cases = 8 }
    };
    public static IEnumerable<string> SkillUris => Skills.Keys.Select(name => $"skill://{name}/SKILL.md");
    public const string Example = """
        {"version":1,"theme":"night","canvas":[960,400],"row":"shop","padding":"space.lg","gap":"space.md","children":[
          {"card":"recruit","title":"Recruit","body":"Add a scout"},
          {"card":"rescue","title":"Rescue","body":"Recover a hero"},
          {"card":"council","title":"Council","body":"Choose a strategy"}
        ]}
        """;
    public const string Night = """
        {"version":1,"name":"night",
         "colors":{"surface.canvas":"#080E1A","surface.card":"#101828","ink.primary":"#F9FAFB","ink.muted":"#CBD5E1"},
         "type":{"type.heading":{"family":"Inter","size":22,"weight":700},"type.body":{"family":"Inter","size":16,"weight":400}},
         "spacing":{"space.sm":12,"space.md":24,"space.lg":32},
         "roles":{"row":{"background":"surface.canvas","gap":"space.md","padding":"space.lg"},
                  "column":{"background":"surface.canvas","gap":"space.md","padding":"space.lg"},
                  "card":{"background":"surface.card","padding":"space.md","gap":"space.sm","radius":"space.sm"},
                  "card.title":{"type":"type.heading","color":"ink.primary"},
                  "card.body":{"type":"type.body","color":"ink.muted"},
                  "text":{"type":"type.body","color":"ink.primary"}}}
        """;
    public static readonly IReadOnlyDictionary<string, string> Skills = new Dictionary<string, string>
    {
        ["agd-compose"] = "Compose a keyed design from a hierarchy and copy. Use design with request.action=create, source=shop.design.json, input=" + Example +
            " Choose row or column for equal tracks. Use inspect for keys and effective bindings. Define a shared card style in components, name it with use and select a variant. Query uses with target components.name before changing defaults.",
        ["agd-revise"] = """
            Revise existing copy without regenerating geometry. Inspect the target first. Use design with request
            {"action":"edit","source":"shop.design.json","expected":"<revision>","edits":[{"target":"shop.rescue.title","set":{"text":"Rescue party"}}],"preview":true}.
            Review changed bounds. On conflict re-read. Use preview instead of edit for an unsaved trial.
            """,
        ["agd-theme-review"] = "Check a design against its theme. Use design with action check. Review missing evidence and role differences. Remove accidental title overrides with set.inherit=true. Use test with widths and themes before export.",
        ["agd-visual-review"] = "Compare a design with reference screens. Run design action review with compare:[\"approved.design.json\"] and preview:true. Inspect named slots, compare layout and type, request a crop with target and judge hierarchy and illustration style. Keep the semantic source for further edits.",
        ["agd-sprites"] = "Use design guide for artwork and sprite examples. Create .art.json layers for a still or .sprite.json clips for motion. Reuse cel keys to link frames. Inspect, trial a replacement with preview, expected revision and input, then edit. Review onion at clip.frame. Export to a fresh directory, retain map.json and verify payload/artifact.json."
    };
}
