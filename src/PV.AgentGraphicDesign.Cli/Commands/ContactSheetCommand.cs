using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using PV.AgentGraphicDesign.Cli.Infrastructure;
using PV.AgentGraphicDesign.Cli.Output;
using PV.AgentGraphicDesign.Core;
using PV.AgentGraphicDesign.Core.Paths;
using PV.AgentGraphicDesign.Core.Persistence;
using PV.AgentGraphicDesign.Core.Rendering;
using Spectre.Console.Cli;

namespace PV.AgentGraphicDesign.Cli.Commands;

/// <summary>
/// Renders vector references into a PNG grid or comparison matrix without opening a store.
/// </summary>
public sealed class ContactSheetCommand : AsyncCommand<ContactSheetCommand.Settings>
{
    public const int MaxDocuments = ContactSheetLayout.MaxEntries;

    private readonly ReviewSheets _sheets;

    public ContactSheetCommand(IRenderer renderer)
    {
        _sheets = new ReviewSheets(renderer);
    }

    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<FILES>")]
        [Description("Vector paths, optionally followed by # and a canonical node GUID")]
        public required string[] Files { get; init; }

        [CommandOption("-o|--output <PATH>")]
        [Description("Output PNG file path")]
        public required string Output { get; init; }

        [CommandOption("--columns <N>")]
        [Description("Grid columns (default: ceil(sqrt(count)))")]
        public int? Columns { get; init; }

        [CommandOption("--cell <PIXELS>")]
        [Description("Square cell size in pixels (default: 128)")]
        public int? Cell { get; init; }

        [CommandOption("--gap <PIXELS>")]
        [Description("Gap between cells and around the edge (default: 8)")]
        public int? Gap { get; init; }

        [CommandOption("--background <COLOR>")]
        [Description("Sheet background color (default: #f4f4f5)")]
        public string? Background { get; init; }

        [CommandOption("--labels")]
        [Description("Print each document's name under its cell")]
        public bool Labels { get; init; }

        [CommandOption("--label <TEXT>")]
        [Description("Reference caption, once per input in order. Use --labels to draw captions")]
        public string[]? Captions { get; init; }

        [CommandOption("--condition <JSON>")]
        [Description("Repeatable object with size and optional background, zoom and label; excludes shorthand")]
        public string[]? Conditions { get; init; }

        [CommandOption("--sizes <LIST>")]
        [Description("Comma-separated native, fit or integer edges from 1 to 4096")]
        public string? Sizes { get; init; }

        [CommandOption("--backgrounds <LIST>")]
        [Description("Comma-separated opaque CSS colours, checker or null (source)")]
        public string? Backgrounds { get; init; }

        [CommandOption("--zoom <N>")]
        [Description("Magnify rendered samples by an integer factor from 1 to 16")]
        public int? Zoom { get; init; }

        [CommandOption("--transpose")]
        [Description("Place references in columns and conditions in rows")]
        public bool Transpose { get; init; }

        [CommandOption("--font-dir <DIR>")]
        [Description("Font directory for tiles and grid labels (repeatable). Matrix captions always use bundled Inter")]
        public string[]? FontDirs { get; init; }

        [CommandOption("--no-system-fonts")]
        [Description("Never use host-installed fonts; unresolved families substitute bundled Inter")]
        public bool NoSystemFonts { get; init; }

        [CommandOption("--strict-fonts")]
        [Description("Fail a tile with FONT_NOT_FOUND when a font family cannot be resolved instead of substituting bundled Inter")]
        public bool StrictFonts { get; init; }

        [CommandOption("-f|--format <FORMAT>")]
        [Description("Output format: text, json (default: text)")]
        public string? Format { get; init; }
    }

    protected override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken ct)
    {
        var parseResult = OutputFormatExtensions.Parse(settings.Format);
        if (!parseResult.Success)
        {
            AgentOutput.WriteError("INVALID_FORMAT", parseResult.Error!, OutputFormat.Json);
            return ExitCodes.InvalidArguments;
        }

        var format = parseResult.Format;

        if (settings.Files.Length == 0)
        {
            AgentOutput.WriteError(EngineErrors.InvalidArguments, "At least one document file is required", format);
            return ExitCodes.InvalidArguments;
        }
        if (settings.Files.Length > MaxDocuments)
        {
            AgentOutput.WriteError(EngineErrors.InvalidArguments,
                $"A contact sheet can hold at most {MaxDocuments} documents", format);
            return ExitCodes.InvalidArguments;
        }
        if (!string.Equals(Path.GetExtension(settings.Output), ".png", StringComparison.OrdinalIgnoreCase))
        {
            AgentOutput.WriteError(EngineErrors.InvalidArguments, "Contact sheets are PNG only; the output path must end with .png", format);
            return ExitCodes.InvalidArguments;
        }

        var options = new ContactSheetOptions
        {
            Columns = settings.Columns,
            CellSize = settings.Cell ?? ContactSheetOptions.DefaultCellSize,
            Gap = settings.Gap ?? ContactSheetOptions.DefaultGap,
            Background = settings.Background,
            Labels = settings.Labels,
            FontDirectories = settings.FontDirs ?? [],
            SystemFonts = !settings.NoSystemFonts,
            StrictFonts = settings.StrictFonts
        };

        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(ct);
        void Interrupt(object? sender, ConsoleCancelEventArgs e)
        {
            e.Cancel = true;
            cancellation.Cancel();
        }
        Console.CancelKeyPress += Interrupt;
        try
        {
            ct = cancellation.Token;
            if (settings.Captions is { Length: > 0 } labels && labels.Length != settings.Files.Length)
                throw SheetConditions.Invalid("Supply one --label per input or omit all reference labels");
            var refs = settings.Files.Select((p, i) => AssetReference.Parse(p,
                settings.Captions is { Length: > 0 } captions ? captions[i] : null)).ToArray();
            if (settings.Conditions?.Length > MatrixSheet.MaxConditions)
                throw SheetConditions.Limit();
            var conditions = SheetConditions.Expand(refs.Length,
                settings.Conditions is { Length: > 0 } list ? list.Select(s => JsonElement.Parse(s)).ToArray() : null,
                Split(settings.Sizes)?.Select(s => int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var n)
                    ? JsonSerializer.SerializeToElement(n) : JsonSerializer.SerializeToElement(s)).ToArray(),
                Split(settings.Backgrounds)?.Select(s => s == "null" ? null : s).ToArray(), settings.Zoom);
            var outputPath = PlatformPaths.FullPath(settings.Output);
            var result = await _sheets.RenderAsync(refs, options, conditions, settings.Transpose,
                Environment.CurrentDirectory, outputPath, ct);
            var json = format == OutputFormat.Json
                ? AgentOutput.PrepareBoundedSuccess(result.Report, ReviewSheets.MaxReportBytes) : null;
            ct.ThrowIfCancellationRequested();
            Publish(outputPath, result.Png, ct);
            if (json is not null)
                Console.WriteLine(json);
            else
            {
                WriteDiagnostics(result.Report);
                AgentOutput.WriteSuccess($"Contact sheet with {refs.Length} reference(s) written to: {Spectre.Console.Markup.Escape(settings.Output)}",
                    format);
            }
            return ExitCodes.Success;
        }
        catch (DocumentEngineException ex)
        {
            AgentOutput.WriteError(ex.Code, ex.Code == EngineErrors.PathEscape
                ? "Sheet paths must be link-free and of the required file type" : ex.Message, format);
            return ex.Code is EngineErrors.InvalidArguments or EngineErrors.InvalidProperty or EngineErrors.InvalidDimensions or "INPUT_TOO_LARGE"
                ? ExitCodes.InvalidArguments
                : ExitCodes.GeneralError;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException)
        {
            AgentOutput.WriteError(EngineErrors.InvalidArguments, "Invalid sheet input or condition", format);
            return ExitCodes.InvalidArguments;
        }
        finally
        {
            Console.CancelKeyPress -= Interrupt;
        }
    }

    private static void WriteDiagnostics(JsonObject report)
    {
        // Follow the bounded map in reference order, then cell order, even after transpose.
        var remaining = 64;
        foreach (var section in new[] { "refs", "cells" })
        {
            if (report[section] is not JsonArray entries)
                continue;
            for (var i = 0; i < entries.Count; i++)
            {
                if (entries[i]?["diagnostics"] is not JsonArray notes)
                    continue;
                foreach (var note in notes)
                {
                    if (remaining-- == 0)
                    {
                        AgentOutput.WriteDiagnostic(RenderDiagnosticCodes.DiagnosticsTruncated,
                            "Showing the first 64 sheet diagnostics. Use -f json. Split inputs or conditions if the map exceeds 4 MiB.",
                            OutputFormat.Text);
                        return;
                    }
                    AgentOutput.WriteDiagnostic(note!["code"]!.GetValue<string>(),
                        $"{section}[{i}]: {note["message"]!.GetValue<string>()}", OutputFormat.Text);
                }
            }
        }
    }

    private static void Publish(string outputPath, byte[] png, CancellationToken ct)
    {
        var directory = Path.GetDirectoryName(outputPath)!;
        var missing = new List<string>();
        for (string? path = directory; path is not null && !Directory.Exists(path); path = Path.GetDirectoryName(path))
            missing.Add(path);
        try
        {
            Directory.CreateDirectory(directory);
            AtomicDocumentFile.WriteAtomic(outputPath, stream => stream.Write(png), true, ct);
        }
        catch
        {
            // Only empty directories missing before this operation, leaf first.
            foreach (var path in missing)
                try { Directory.Delete(path); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    private static List<string>? Split(string? list)
    {
        if (list is null)
            return null;
        var result = new List<string>();
        int depth = 0, start = 0;
        for (var i = 0; i <= list.Length; i++)
        {
            if (i < list.Length)
            {
                if (list[i] == '(') depth++;
                if (list[i] == ')' && --depth < 0) throw SheetConditions.Invalid("Unexpected closing parenthesis");
                if (list[i] != ',' || depth != 0) continue;
            }
            if (result.Count == MatrixSheet.MaxConditions)
                throw SheetConditions.Limit();
            var item = list[start..i].Trim();
            if (item.Length == 0 || depth != 0)
                throw SheetConditions.Invalid("Expected a non-empty, balanced list");
            result.Add(item);
            start = i + 1;
        }
        return result;
    }
}
