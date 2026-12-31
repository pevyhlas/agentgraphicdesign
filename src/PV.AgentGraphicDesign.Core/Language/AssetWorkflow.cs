namespace PV.AgentGraphicDesign.Core.Language;

internal sealed record AssetWorkflow(int Version, string Manifest, Dictionary<string, string> Routes,
    Dictionary<string, string[]>? Groups = null, string? Baseline = null, Dictionary<string, string>? Recipes = null);
