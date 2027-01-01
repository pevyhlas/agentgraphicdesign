namespace PV.AgentGraphicDesign.Core.Compiler;

public static class DesignCatalog
{
    public const string DeliveryExample = """
        {"version":1,"inputs":{"mark":{"file":"mark.png","sha256":"PIN"}},
        "outputs":{"card":{"layers":[{"input":"mark","trim":true}],"widths":[244,360,488,800],"format":"webp","quality":89},
        "icon":{"layers":[{"input":"mark","trim":true,"padding":4}],"canvas":[64,64],"widths":[16,32,64],"densities":[1,2],"analyze":["#ffffff","#181818"]},
        "social":{"layers":[{"input":"mark","fit":"cover","focus":[0.5,0.3]}],"canvas":[1200,630],"background":"#ffffff","widths":[1200],"format":"jpeg","quality":90}},
        "gallery":"Site artwork","board":{"rows":["mark"],"columns":[{"key":"small","size":16,"zoom":4},{"key":"dark","size":64,"background":"#181818"}]}}
        """;
    public const string Project = """
        {"version":1,"families":{"controls":{"subjects":{"shop":"shop.design.json"},
        "variants":{"idle":{},"hover":{"state":"hover"}},"scales":[1,2],"slice":[16,16,16,16]}}}
        """;
    public const string SystemExample = """
        {"version":1,"components":{"notice":{"defaults":{"gap":"space.sm"}}}}
        """;
    public const string CaptureExample = """
        {"regions":{"shop.first":{"rect":{"x":32,"y":32,"width":280,"height":330},"allow":0}},"tolerance":0}
        """;
    public static object Topic(string? topic)
    {
        static System.Text.Json.Nodes.JsonNode Json(string text) => System.Text.Json.Nodes.JsonNode.Parse(text)!;
        if (topic == null) return Guide;
        if (topic == "index") return new
        {
            start = "Read one topic: agd design guide TOPIC or design {action:'guide',target:'TOPIC'}. Inspect project assets before creating new ones.",
            topics = Skills.Keys.Select(k => k[4..]),
            capabilities = new
            {
                sources = new[] { ".design.json", ".agd.json" },
                workflow = "setup for build requirements, trace/stage .workflow.json for selected manifest previews, link for pinned PNG copies",
                output = "PNG, 1..4x, optional slice margins",
                capture = "Equal-size noninterlaced RGB8 or RGBA8 PNG screenshots",
                matrix = "Review pinned contexts in .matrix.json with optional offline diagnostic gallery",
                gallery = "Export paired layouts with type and bounds across widths, themes and states",
                motion = "Share illustrations across sprite cels, edit regional filters and compare exposure timing. See guide motion.",
                film = "Compose shots with shared artwork, render PNG/WAV or Motion JPEG AVI and review decoded frames at viewing size",
                delivery = ".delivery.json: check/export compositions, WebP/JPEG, boards, paired comparisons, offline gallery and PNG legibility",
                system = "card styles, colors, type, spacing, radii, states",
                artwork = "Inspect, preview and edit a shared PNG pin in design.assets.json. See guide project.",
                unsupported = "custom shaders, animated families, automatic art approval"
            }
        };
        if (!Skills.TryGetValue("agd-" + topic, out var instructions))
            throw new System.Text.Json.JsonException("Unknown topic. Read agd design guide index.");
        if (topic == "workflow") return new
        {
            instructions,
            requirements = Json("""{"version":1,"tool":"agd","requires":["assets.trace","assets.stage","image.link"]}"""),
            workflow = Json("""
                {"version":1,"manifest":"assets.json","routes":{"ui/mark.png":"generated/mark.png"},
                "groups":{"icons":["ui/mark.png"]},"baseline":"installed","recipes":{"mark.agd.json":"mark artwork"}}
                """),
            manifest = Json("""{"version":1,"outputRoot":"generated","assets":[{"source":"mark.agd.json","output":"generated/mark.png"}]}""")
        };
        if (topic == "project") return new
        {
            instructions,
            project = Json(Project),
            library = Json("""
                {"icons.mark":{"file":"mark.png","sha256":"MARK_PIN","width":64,"height":64,"provenance":"review/mark.json",
                 "themes":{"night":{"file":"moon.png","sha256":"MOON_PIN","width":64,"height":64,"provenance":"review/moon.json"}}}}
                """),
            replacement = Json("""
                {"file":"next.png","sha256":"NEXT_PIN","width":64,"height":64,"provenance":"review/next.json"}
                """),
            system = Json(SystemExample),
            design = Json(Example.Replace("\"theme\":", "\"system\":\"common\",\"theme\":").Replace("\"card\":", "\"use\":\"notice\",\"card\":")),
            theme = Json(Night.Replace("\"roles\":{", "\"roles\":{\"card.hover\":{\"background\":\"surface.canvas\",\"padding\":\"space.md\",\"gap\":\"space.sm\",\"radius\":\"space.sm\"},"))
        };
        if (topic == "capture") return new { instructions, input = Json(CaptureExample) };
        if (topic == "film") return new
        {
            instructions,
            production = Json("""
                {"mode":"master","checkpoints":"parts","profile":"web"}
                """),
            graphic = Json("""
                {"key":"light","start":0,"length":15,"x":40,"y":40,"width":200,"height":200,
                "anchor":{"shot":"opening","x":400,"y":250},"graphic":{"kind":"ring","color":"#FFC031"}}
                """),
            tracks = Json("""{"voice":{"gain":500,"envelope":[{"frame":15,"gain":1000}]}}"""),
            assess = Json("""{"mode":"assess","decoded":"decoded","start":0,"count":32,"maxError":12}"""),
            view = Json("""
                {"width":360,"samples":[5,15,25],"regions":{"label":{"x":48,"y":560,"width":512,"height":96}}}
                """),
            shared = Json("""
                {"artwork":{"heading":{"graphic":{"kind":"title","size":48,"text":"First"}}},
                 "overlays":[{"key":"intro","use":"heading","start":0,"length":15,"x":48,"y":560,"width":512,"height":96},
                             {"key":"next","use":"heading","text":"Second","start":15,"length":15,"x":48,"y":560,"width":512,"height":96}]}
                """),
            film = Json("""
                {"version":1,"width":1280,"height":720,"fps":30,"safe":36,"moments":[0,15,29,30],
                 "shots":[{"key":"opening","length":30,"still":{"file":"title.png","sha256":"TITLE_PIN"},"fadeIn":8},
                          {"key":"action","length":2,"frames":{"0":{"file":"a.png","sha256":"A_PIN"},"1":{"file":"b.png","sha256":"B_PIN"}}}]}
                """),
            overlay = Json("""
                {"key":"label","image":{"file":"caption.png","sha256":"PIN"},"start":5,"length":20,
                 "x":48,"y":580,"width":512,"height":80,"opacity":0,"to":{"x":48,"y":560,"opacity":255}}
                """),
            camera = Json("""
                {"from":{"x":0,"y":0,"width":1280,"height":720},"to":{"x":128,"y":72,"width":1024,"height":576}}
                """),
            audio = Json("""[{"key":"click","start":15,"sound":{"file":"click.wav","sha256":"PIN"}}]"""),
            editing = Json("""
                {"templates":{"reveal":{"fadeIn":8}},"mix":true,
                 "captions":[{"start":0,"length":30,"text":"The gate opens."}],
                 "wipe":{"direction":"right","length":8},
                 "via":[{"frame":8,"value":{"x":48,"y":560,"opacity":255}}],"curve":"easeOut"}
                """),
            incremental = new
            {
                action = "film",
                source = "edit.film.json",
                output = "next",
                previous = "master",
                expected = "INDEX_SHA256",
                input = new { mode = "frames" }
            },
            request = new { action = "film", source = "edit.film.json", output = "movie", input = new { mode = "avi" } }
        };
        if (topic == "motion") return new
        {
            instructions,
            sprite = Json("""
                {"version":1,"key":"signal","ticksPerSecond":60,
                 "illustrations":[{"version":1,"key":"mark","width":16,"height":16,
                  "layers":[{"key":"dot","shape":"ellipse","rect":[4,4,8,8],"color":"#20C997FF"}]}],
                 "cels":[{"version":1,"key":"rest","width":16,"height":16,"base":{"key":"mark","offset":[0,0]},"layers":[]},
                  {"version":1,"key":"active","width":16,"height":16,"base":{"key":"mark","offset":[-2,1]},"layers":[],
                   "adjustments":[{"key":"stripe","rect":[0,4,8,8],"filter":"invert","visible":false}]}],
                 "clips":[{"key":"idle","direction":"front","variant":"normal","loop":true,"frames":[
                  {"key":"a","cel":"rest","ticks":15,"pivot":[8,8]},
                  {"key":"b","cel":"active","ticks":6,"pivot":[8,8],"sockets":{"tip":[6,5]}},
                  {"key":"c","cel":"rest","ticks":9,"pivot":[8,8]}]}]}
                """),
            input = Json("""
                [{"target":"active.adjustments.stripe","adjustment":{"key":"stripe","rect":[0,4,8,8],"filter":"invert"}},
                 {"target":"idle.b","frame":{"key":"b","cel":"active","ticks":11,"pivot":[8,8],"sockets":{"tip":[6,5]}}}]
                """)
        };
        if (topic == "gallery") return new
        {
            instructions,
            design = Json(Example),
            request = new
            {
                action = "gallery",
                source = "shop.design.json",
                compare = new[] { "before.design.json" },
                widths = new[] { 640, 960 },
                target = "shop.recruit",
                output = "layouts"
            }
        };
        if (topic == "matrix") return new
        {
            instructions,
            matrix = Json("""
                {"version":1,"subjects":{"cue":{"sizes":{"p32":{"width":32,"height":32}},
                "themes":["night"],"states":["idle"],"source":"toolbar.cue","analyze":["#181818","#ffffff"],"rules":{"gap":4}}},
                "referenceRoot":"before","actualRoot":"after",
                "reference":{"cue.p32.night.idle":{"file":"cue.png","sha256":"BASE_PIN","style":{"gap":4}}},
                "actual":{"cue.p32.night.idle":{"file":"cue.png","sha256":"CURRENT_PIN","style":{"gap":4}}}}
                """),
            request = new { action = "matrix", source = "ui.matrix.json", output = "evidence" }
        };
        if (topic == "delivery") return new { instructions, recipe = Json(DeliveryExample) };
        if (topic == "web") return new
        {
            instructions,
            request = new { action = "capture", source = "actual.png", compare = new[] { "approved.png" }, preview = true },
            cli = "agd design capture actual.png --compare approved.png --preview"
        };
        return new { instructions };
    }

    public static object Guide => new
    {
        index = Topic("index"),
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
        ["agd-motion"] = "Read design guide motion. Setup checks the build feature motion.illustrations. Execution requires Linux x64; check get_capabilities domains.sharedIllustrations on MCP. Save sprite as signal.sprite.json, or its illustrations[0] alone as mark.art.json for a still. Inspect first. Check cases[0].cels for base placements and uses across clips. " +
            "Preview the sprite with the guide input and expected revision. Compare pixelsChanged and previousTick with tick: only b changes pixels and c moves from 21 to 26. Edit with the same input and revision. " +
            "Replace a shared definition with illustration at illustrations.mark or one adjustment with adjustment at active.adjustments.stripe. On RESOURCE_LIMIT reduce pixel work for budget errors. For large edit reports select clip.frame; this still applies the full batch. Reinspect on conflict. Export the whole clip separately into a fresh directory; verify payload/artifact.json and retain map.json.",
        ["agd-gallery"] = "Read design guide gallery. Save design as before.design.json and shop.design.json. Change the first title in shop.design.json to Recruitment. Run agd design gallery shop.design.json --compare before.design.json --widths 640,960 --target shop.recruit -o layouts or send the guide request. For theme or artwork edits preserve separate directories with their own dependencies. Add themes and states for up to eight pairs. Review index.html and index.json even on failure. Focus narrows slot comparisons; checks cover the full layout. Check missing evidence before claiming a repair. Open PNGs at native size for visual judgment. Repeat into a fresh directory.",
        ["agd-film"] = "Read design guide target film. Pin local RGBA8 PNGs by lowercase SHA-256. One still is a hold; frames are zero-based per shot. Choose moments in absolute frames. Run agd design film edit.film.json -o review or design action film. Inspect board.png and index.html, resolving holes before production. " +
            "Merge shared into film to reuse named artwork. Set use instead of image, frames or graphic. Only titles allow replacement text. Check artworkUses in the review index before editing. Add view to assess input for 1..8 increasing absolute samples, width up to 640 without enlargement and optional named canvas regions. Inspect view.png at 1:1 with assessment.json. Low regional contrast and title estimates are advisory. " +
            "For long exports use mode master with a separate existing checkpoints directory. Resume with a map of part names to independently saved index digests. Use title, ring, glow, particles or sweep graphics, optional source anchors and named mix tracks. Encode externally per delivery.json. Assess 1..64 decoded PNGs with previous and expected; inspect timing and readability separately. " +
            "Use the guide's editing examples separately: templates on film, template on shot instead of camera or fades; wipe on an incoming shot; via and curve on camera or moving overlay. Choose linear, easeIn, easeOut or smoothstep. Use complete local frames instead of image for animated overlays. Place safe artwork in overlays. " +
            "Audio uses canonical mono PCM16 48000 Hz WAV. Enable mix for overlap, cue gain in thousandths and fadeIn/fadeOut lengths in frames. Plain captions produce captions.vtt. Request input mode frames for a PNG/WAV master or avi for lossy Motion JPEG, always into a fresh output. For iteration add start and count to input. Reuse trusted PNG masters with previous and independently retained expected index digest. Verify the complete cut before acceptance.",
        ["agd-matrix"] = "Review PNGs in context. Get design guide target matrix. Declare subjects, named pixel sizes, themes and states independently of the files. Bind reference and actual by subject.size.theme.state with trusted lowercase SHA-256 pins under relative roots. Supply optional source, size.region, analyze grounds and style rules (gap, font, fontSize, weight, color) with observed style per pin. Run agd design matrix ui.matrix.json -o NEW or design action matrix with source and output. Inspect failures first in index.html and index.json even on a negative verdict. Toggle difference and weak contrast masks. Compare at native size. Foreground checks need alpha. Missing evidence needs recapture; verify the context before accepting changes. Never refresh a baseline automatically.",
        ["agd-workflow"] = "Find a shipped asset and stage a selected comparison. Read guide target workflow. Run setup with project requirements; compare package and revision with trusted pins. Save workflow and manifest beside the sources. Trace ui.workflow.json with target ui/mark.png, group:icons or source:mark.agd.json. Check routes, shared dependencies and recipe labels before editing a copy. Stage the same selection with output set to a new directory. Inspect index.json, PNG sheets and diagnostics. External outputs need their own producer. Run full assets check separately. For a verified RGBA8 PNG use link with target icons.mark, expected set to the independent PNG SHA-256 and a fresh output. Inspect the proposed design.assets.json before adoption.",
        ["agd-delivery"] = "Compose rendered artwork and export responsive images. Get the recipe with design action guide, target delivery. Save recipe as site.delivery.json beside a verified RGBA8 mark.png. Replace PIN with its lowercase SHA-256. Run check, then export with output set to a fresh folder. Read index.json for srcset, imageSet and board cells. Set gallery to a title for offline index.html. On PNG groups use analyze:[\"#fff\",\"#181818\"] for silhouette and contrast advisories. Inspect small sizes by eye. Layers paint in order; fit contain, cover or circle. Use screenshot:true only for review inputs. Add comparisons:{\"phone.dark\":{\"reference\":\"approved\",\"actual\":\"current\"}} with pinned input names. Resolve drift before exporting. Use project for incremental PNGs and CLI assets build/check for manifest batches up to 512 documents.",
        ["agd-project"] = "Build asset families. Read guide project. Save project, system, design and theme as ui.project.json, common.system.json, shop.design.json and night.theme.json. Inspect ui.project.json; impact with target components.notice or a project-relative path. Build with output first. Retain the revision. After edits diff with previous:first and expected:<revision>, then build with those fields and output second. Damaged PNGs fail diff; rebuild cold if the index changed. Target controls.shop for a subset. " +
            "For artwork.library, supply reviewed 64×64 RGBA PNGs mark.png, moon.png and next.png. Fill in their lowercase SHA-256 pins and provenance. Save library as design.assets.json and set the first card's icon to icons.mark. Inspect design.assets.json. Set target icons.mark, omit themes for the default or pass themes:[\"night\"] for that existing pin. Check project impact with the exact pin: selector from project inspect. Preview with input set to the complete replacement and expected set to the library revision. Review the PNG and provenance before edit with the same arguments. Retest each affected design.",
        ["agd-capture"] = "Measure runtime PNG changes. Send design {\"action\":\"capture\",\"source\":\"actual.png\",\"compare\":[\"approved.png\"],\"preview\":true}. Read cases and inspect the first failing crop. For named regions set input to " + CaptureExample +
            " Use equal-size noninterlaced RGB8 or RGBA8 PNGs. Match viewport, state and theme before changing tolerances. Recheck failures and judge readability separately.",
        ["agd-web"] = "Compare supplied website screenshots with design action capture. Pair actual.png and approved.png at identical pixel dimensions, viewport, device scale, text zoom, fonts, theme and state. Use RGB8 or RGBA8 PNG; RGB is opaque. Check phone and desktop separately. Review cases and crop; fix the source and recapture before raising tolerance. Check accessibility and network requests separately. For a theme edit, use project impact on the role or token, then pinned diff for changed targets. Run design test for contrast. Keep assets build for WebP and web-icon for SVG.",
        ["agd-compose"] = "Compose a keyed design from a hierarchy and copy. Use design with request.action=create, source=shop.design.json, input=" + Example +
            " Choose row or column for equal tracks. Use inspect for keys and effective bindings. Define a shared card style in components, name it with use and select a variant. Query uses with target components.name before changing defaults.",
        ["agd-revise"] = """
            Revise existing copy without regenerating geometry. Inspect the target first. Use design with request
            {"action":"edit","source":"shop.design.json","expected":"<revision>","edits":[{"target":"shop.rescue.title","set":{"text":"Rescue party"}}],"preview":true}.
            Review changed bounds. On conflict re-read. Use preview instead of edit for an unsaved trial.
            """,
        ["agd-theme-review"] = "Check a design against its theme. Use design with action check. Review missing evidence and role differences. Remove accidental title overrides with set.inherit=true. Use test with widths and themes before export. After a theme edit, inspect the design for effective properties and a fresh revision. Project impact lists possible users; diff with previous and its saved digest identifies targets to rebuild.",
        ["agd-visual-review"] = "Compare a design with reference screens. Run design action review with compare:[\"approved.design.json\"] and preview:true. Inspect named slots, compare layout and type, request a crop with target and judge hierarchy and illustration style. Keep the semantic source for further edits.",
        ["agd-sprites"] = "Use design guide for artwork and sprite examples. Create .art.json layers for a still or .sprite.json clips for motion. Reuse cel keys to link frames. Inspect, trial a replacement with preview, expected revision and input, then edit. Review onion at clip.frame. Export to a fresh directory, retain map.json and verify payload/artifact.json."
    };
}
