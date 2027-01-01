using System.ComponentModel;
using System.Text.Json;
using PV.AgentGraphicDesign.Cli.Output;
using PV.AgentGraphicDesign.Core;
using PV.AgentGraphicDesign.Core.Compiler;
using PV.AgentGraphicDesign.Core.Rendering;
using PV.AgentGraphicDesign.Skia;
using Spectre.Console.Cli;

namespace PV.AgentGraphicDesign.Cli.Commands;

public sealed class DesignCommand(IRenderer renderer) : Command<DesignCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<ACTION>")]
        [Description("guide [TOPIC], schema, setup, trace, stage, link, create, inspect, uses, preview, onion, edit, check, review, test, export, impact, build, diff, capture, matrix, gallery or film")]
        public required string Action { get; init; }
        [CommandArgument(1, "[SOURCE]")] public string? Source { get; init; }
        [CommandOption("--target <KEY>")] public string? Target { get; init; }
        [CommandOption("--expected <REVISION>")] public string? Expected { get; init; }
        [CommandOption("--edits <JSON>")] public string? Edits { get; init; }
        [CommandOption("--input <JSON>")] public string? Input { get; init; }
        [CommandOption("--preview")] public bool Preview { get; init; }
        [CommandOption("-o|--output <FILE>")] public string? Output { get; init; }
        [CommandOption("--widths <CSV>")] public string? Widths { get; init; }
        [CommandOption("--themes <CSV>")] public string? Themes { get; init; }
        [CommandOption("--states <CSV>")] public string? States { get; init; }
        [CommandOption("--compare <CSV>")] public string? Compare { get; init; }
        [CommandOption("--previous <DIR>")] public string? Previous { get; init; }
    }

    protected override int Execute(CommandContext context, Settings settings, CancellationToken ct)
    {
        try
        {
            if (settings.Action is "guide" or "schema")
            {
                Console.WriteLine(JsonSerializer.Serialize(settings.Action == "guide" ? DesignCatalog.Topic(settings.Source) : Core.Language.DesignSchema.Create()));
                return 0;
            }
            if (settings.Source == null) throw new JsonException("Supply a source. See agd design guide index.");
            var args = new Dictionary<string, object> { ["action"] = settings.Action, ["source"] = settings.Source, ["preview"] = settings.Preview };
            if (settings.Target != null) args.Add("target", settings.Target);
            if (settings.Expected != null) args.Add("expected", settings.Expected);
            if (settings.Previous != null) args.Add("previous", settings.Previous);
            if (settings.Output != null) args.Add("output", settings.Output);
            if (settings.Input != null) args.Add("input", JsonSerializer.Deserialize<JsonElement>(settings.Input));
            if (settings.Edits != null) args.Add("edits", JsonSerializer.Deserialize<JsonElement>(settings.Edits));
            if (settings.Themes != null) args.Add("themes", settings.Themes.Split(','));
            if (settings.States != null) args.Add("states", settings.States.Split(','));
            if (settings.Compare != null) args.Add("compare", settings.Compare.Split(','));
            if (settings.Widths != null) args.Add("widths", settings.Widths.Split(',').Select(int.Parse).ToArray());
            using var fonts = new SkiaTextMeasurer(new FontPolicy { SystemFonts = false });
            var request = DesignService.ReadRequest(JsonSerializer.Serialize(args));
            var result = new DesignService(fonts, renderer, sheets: new SkiaContactSheetRenderer(renderer)).Run(request, ct);
            Console.WriteLine(JsonSerializer.Serialize(result, JsonSerializerOptions.Web));
            return (settings.Action is "setup" or "check" or "test" or "review" or "capture" or "diff" or "matrix" or "gallery" or "film" ||
                settings.Source.EndsWith(".delivery.json", StringComparison.Ordinal)) && result.Report.Verdict != "pass" ? 1 : 0;
        }
        catch (Exception ex) when (ex is JsonException or DocumentEngineException or FormatException or OverflowException or IOException or UnauthorizedAccessException)
        {
            var (code, message) = ex switch
            {
                DocumentEngineException engine => (engine.Code, engine.Message),
                UnauthorizedAccessException => ("ACCESS_DENIED", "Access denied."),
                FileNotFoundException => ("FILE_NOT_FOUND", "Missing design input."),
                DirectoryNotFoundException => ("DIRECTORY_NOT_FOUND", "Missing project directory."),
                IOException => ("IO_ERROR", "Cannot read or write design files."),
                _ => ("DESIGN_INPUT", ex.Message)
            };
            AgentOutput.WriteError(code, message, OutputFormat.Json);
            return 2;
        }
    }
}
