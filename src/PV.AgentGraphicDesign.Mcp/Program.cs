using System.Reflection;
using System.Text;
using System.Text.Json;
using PV.AgentGraphicDesign.Core;
using PV.AgentGraphicDesign.Core.Layout;
using PV.AgentGraphicDesign.Core.Paths;
using PV.AgentGraphicDesign.Core.Persistence;
using PV.AgentGraphicDesign.Core.Pixels;
using PV.AgentGraphicDesign.Core.Rendering;
using PV.AgentGraphicDesign.Mcp.Resources;
using PV.AgentGraphicDesign.Mcp.Tools;
using PV.AgentGraphicDesign.Mcp.Transport;
using PV.AgentGraphicDesign.Skia;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using ModelContextProtocol.Extensions.Skills;
using PV.AgentGraphicDesign.Core.Compiler;

namespace PV.AgentGraphicDesign.Mcp;

public static class Program
{
    public const int UsageExitCode = 2;

    public static async Task<int> Main(string[] args)
    {
        var parsed = ParseArguments(args);
        if (!parsed.Success)
        {
            Console.Error.WriteLine($"agd-mcp: {parsed.Error}");
            Console.Error.WriteLine("Try 'agd-mcp --help' for usage.");
            return UsageExitCode;
        }

        if (parsed.ShowHelp)
        {
            PrintHelp();
            return 0;
        }

        if (parsed.ShowVersion)
        {
            Console.WriteLine($"agd-mcp {GetVersion()}");
            return 0;
        }

        try
        {
            var workingDirectory = PlatformPaths.FullPath(parsed.WorkingDirectory ?? Environment.CurrentDirectory);
            var builder = Host.CreateEmptyApplicationBuilder(settings: null);

            builder.Services.AddSingleton(_ => new PathConfinement(workingDirectory));
            // Native pixel operation surface: construction is I/O-free (no discovery, store or hidden state).
            builder.Services.AddSingleton<NativePixelService>();
            builder.Services.AddSingleton<IDocumentStore>(_ => new FileDocumentStore(workingDirectory));
            builder.Services.AddSingleton<IRenderer, SkiaRenderer>();
            builder.Services.AddSingleton<ITextMeasurer, SkiaTextMeasurer>();
            builder.Services.AddSingleton<IContactSheetRenderer>(sp => new SkiaContactSheetRenderer(sp.GetRequiredService<IRenderer>()));
            builder.Services.AddSingleton<IDocumentEngine>(sp => new DocumentEngine(
                sp.GetRequiredService<IDocumentStore>(),
                exportAdapters: null,
                sp.GetRequiredService<IRenderer>(),
                sp.GetRequiredService<ITextMeasurer>(),
                sp.GetRequiredService<IContactSheetRenderer>(),
                measurerFactory: policy => new SkiaTextMeasurer(policy)));

#pragma warning disable MCPEXP005 // Optional protocol extension backed by the offline catalog.
            builder.Services
                .AddMcpServer(options =>
                {
                    options.ServerInfo = new()
                    {
                        Name = "agd-mcp",
                        Version = GetVersion()
                    };
                })
                .WithSkillPackages(DesignCatalog.Skills.Select(pair => McpServerSkillPackage.Create(
                    [McpServerSkillFile.FromText("SKILL.md", $"---\nname: {pair.Key}\ndescription: {pair.Value.Split('.')[0]}.\n---\n\n{pair.Value}\n")])))
#pragma warning restore MCPEXP005
                .WithRequestFilters(filters =>
                {
                    filters.AddCallToolFilter(next => async (request, cancellationToken) =>
                    {
                        // Native pixel ingress seam: validate the ORIGINAL argument bytes preserved by
                        // RawCapturingStdioServerTransport before typed binding can erase the evidence.
                        // No-op for non-native tools (and until the native tools are registered).
                        var admission = NativePixelToolGate.Admit(
                            request.Params?.Name,
                            request.JsonRpcRequest.Context?.Items);
                        if (admission is not null)
                        {
                            return admission;
                        }

                        try
                        {
                            // The SDK otherwise ignores obsolete/unknown arguments during binding.
                            if (request.Params?.Name == "render_contact_sheet")
                            {
                                if (request.JsonRpcRequest.Context?.Items?[RawCapturingStdioServerTransport.RawUtf8ItemKey] is not byte[] original ||
                                    request.Params.Arguments is not { } sheet || !sheet.ContainsKey("refs") ||
                                    sheet.Keys.Any(k => k is not ("refs" or "columns" or "cell" or "labels" or "fontDirs" or
                                        "systemFonts" or "strictFonts" or "conditions" or "sizes" or "backgrounds" or
                                        "zoom" or "transpose" or "gap" or "background")))
                                    return ToolResult.Fail(EngineErrors.InvalidArguments, "Expected refs and documented sheet options; paths was removed.");
                                using var checkedSheet = JsonDocument.Parse(original, new JsonDocumentOptions { AllowDuplicateProperties = false });
                                // The SDK can coerce numeric strings before invoking the typed method.
                                // Preserve the advertised JSON types for the sheet's integer options.
                                foreach (var (name, value) in sheet)
                                {
                                    if (name is not ("zoom" or "columns" or "gap" or "cell"))
                                        continue;
                                    if (value.ValueKind == JsonValueKind.Null && name is "zoom" or "columns")
                                        continue;
                                    if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out _))
                                        return ToolResult.Fail(EngineErrors.InvalidArguments, $"Expected an integer for {name}");
                                }
                                var refs = sheet["refs"];
                                if (refs.ValueKind != JsonValueKind.Array || refs.EnumerateArray().Any(r =>
                                    r.ValueKind != JsonValueKind.Object || !r.TryGetProperty("document", out _) ||
                                    r.EnumerateObject().Any(p => p.Name is not ("document" or "nodeId" or "label") ||
                                        p.Value.ValueKind != JsonValueKind.String && !(p.Name != "document" && p.Value.ValueKind == JsonValueKind.Null))))
                                    return ToolResult.Fail(EngineErrors.InvalidArguments, "Expected {document, nodeId?, label?} references");
                            }
                            if (request.Params?.Name == "design")
                            {
                                if (request.JsonRpcRequest.Context?.Items?[RawCapturingStdioServerTransport.RawUtf8ItemKey] is not byte[] raw ||
                                    raw.Length > 524288 || request.Params.Arguments is not { Count: 1 } argsMap || !argsMap.ContainsKey("request"))
                                    return ToolResult.Fail("DESIGN_INPUT", "Expected one bounded request object.");
                                using var verified = JsonDocument.Parse(raw, new JsonDocumentOptions { AllowDuplicateProperties = false });
                            }
                            return await next(request, cancellationToken);
                        }
                        catch (JsonException)
                        {
                            return ToolResult.Fail(EngineErrors.InvalidArguments, "Arguments do not match the discovered tool schema");
                        }
                        catch (Exception ex) when (ToolResult.IsExpectedException(ex))
                        {
                            return ToolResult.FromException(ex, "TOOL_FAILED");
                        }
                    });
                })
                .WithToolsFromAssembly()
                .WithResourcesFromAssembly();

            // Replace the SDK's sealed stdio transport (which parses params first, losing the
            // original bytes) with a raw-capturing transport, and run the server ourselves since
            // the SDK's single-session hosted service is only wired by WithStdioServerTransport().
            builder.Services.AddSingleton<ITransport>(sp => new RawCapturingStdioServerTransport(
                Console.OpenStandardInput(),
                Console.OpenStandardOutput(),
                sp.GetService<ILoggerFactory>()));
            builder.Services.AddSingleton<McpServer>(sp => McpServer.Create(
                sp.GetRequiredService<ITransport>(),
                sp.GetRequiredService<IOptions<McpServerOptions>>().Value,
                sp.GetService<ILoggerFactory>() ?? NullLoggerFactory.Instance,
                sp));
            builder.Services.AddHostedService<AgdMcpServerRunner>();

            var app = builder.Build();
            await app.RunAsync();
            return 0;
        }
        catch (OperationCanceledException)
        {
            return 130;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Console.Error.WriteLine("agd-mcp: unable to start with the requested working directory");
            return UsageExitCode;
        }
    }

    public static StartupArguments ParseArguments(IReadOnlyList<string> args)
    {
        string? workingDirectory = null;
        var showHelp = false;
        var showVersion = false;
        var seenWorkingDirectory = false;
        var seenHelp = false;
        var seenVersion = false;

        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "-h" or "--help":
                    if (seenHelp)
                    {
                        return StartupArguments.Fail("Duplicate help option");
                    }
                    seenHelp = true;
                    showHelp = true;
                    break;

                case "-v" or "--version":
                    if (seenVersion)
                    {
                        return StartupArguments.Fail("Duplicate version option");
                    }
                    seenVersion = true;
                    showVersion = true;
                    break;

                case "-w" or "--working-directory":
                    if (seenWorkingDirectory)
                    {
                        return StartupArguments.Fail("Duplicate working-directory option");
                    }
                    if (i + 1 >= args.Count || LooksLikeOption(args[i + 1]))
                    {
                        return StartupArguments.Fail("Working-directory option requires a path value");
                    }
                    seenWorkingDirectory = true;
                    workingDirectory = args[++i];
                    break;

                default:
                    return StartupArguments.Fail($"Unknown option '{arg}'");
            }
        }

        if ((showHelp || showVersion) && args.Count != 1)
        {
            return StartupArguments.Fail("Help and version options must be used alone");
        }

        return new StartupArguments(true, showHelp, showVersion, workingDirectory, null);
    }

    private static bool LooksLikeOption(string value) => value.StartsWith('-');

    private static void PrintHelp()
    {
        Console.WriteLine($"agd-mcp {GetVersion()} - Agent Graphic Design MCP Server");
        Console.WriteLine();
        Console.WriteLine("USAGE:");
        Console.WriteLine("    agd-mcp [OPTIONS]");
        Console.WriteLine();
        Console.WriteLine("OPTIONS:");
        Console.WriteLine("    -w, --working-directory <PATH>  Working directory for documents (default: current directory)");
        Console.WriteLine("    -h, --help                      Show this help message");
        Console.WriteLine("    -v, --version                   Show version information");
        Console.WriteLine();
        Console.WriteLine("AVAILABLE TOOLS:");
        foreach (var toolName in GetToolNames())
        {
            Console.WriteLine($"    {toolName}");
        }
        Console.WriteLine();
        Console.WriteLine("AVAILABLE RESOURCES (read-only):");
        foreach (var (uri, mimeType) in GetResourceUris())
        {
            Console.WriteLine($"    {uri}  ({mimeType})");
        }
    }

    internal static IEnumerable<(string Uri, string MimeType)> GetResourceUris()
    {
        return typeof(DocumentResources).GetMethods(BindingFlags.Static | BindingFlags.Public)
            .Select(method => method.GetCustomAttribute<McpServerResourceAttribute>())
            .Where(attribute => attribute?.UriTemplate is not null)
            .Select(attribute => (attribute!.UriTemplate!, attribute.MimeType ?? "application/octet-stream"))
            .Concat(DesignCatalog.SkillUris.Select(uri => (uri, "text/markdown")))
            .OrderBy(item => item.Item1, StringComparer.Ordinal);
    }

    internal static IEnumerable<string> GetToolNames()
    {
        return typeof(Program).Assembly.GetTypes()
            .Where(type => type.GetCustomAttribute<McpServerToolTypeAttribute>() is not null)
            .SelectMany(type => type.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public))
            .Select(method => (Method: method, Attribute: method.GetCustomAttribute<McpServerToolAttribute>()))
            .Where(item => item.Attribute is not null)
            .Select(item => item.Attribute!.Name ?? ToSnakeCase(item.Method.Name))
            .OrderBy(name => name, StringComparer.Ordinal);
    }

    private static string ToSnakeCase(string value)
    {
        var builder = new StringBuilder(value.Length + 8);
        for (var i = 0; i < value.Length; i++)
        {
            var current = value[i];
            if (char.IsUpper(current) && i > 0 &&
                (char.IsLower(value[i - 1]) || (i + 1 < value.Length && char.IsLower(value[i + 1]))))
            {
                builder.Append('_');
            }
            builder.Append(char.ToLowerInvariant(current));
        }
        return builder.ToString();
    }

    internal static string GetVersion()
    {
        var assembly = typeof(Program).Assembly;
        return assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString()
            ?? "unknown";
    }
}

public sealed record StartupArguments(
    bool Success,
    bool ShowHelp,
    bool ShowVersion,
    string? WorkingDirectory,
    string? Error)
{
    public static StartupArguments Fail(string error) => new(false, false, false, null, error);
}
