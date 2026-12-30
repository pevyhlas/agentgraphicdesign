namespace FTPlus.AgentGraphicDesign.Core.Assets;

/// <summary>Paths are slash-separated and relative to the manifest directory.</summary>
public sealed record AssetFileResult(string Path, string Status);

/// <summary>Source and Output are slash-separated paths relative to the manifest directory.</summary>
public sealed record AssetPipelineDiagnostic(string Source, string Output, string Code, string Message);

public sealed record AssetSource(string Path, string? SourceSha256, Guid DocumentId, long Revision);

public sealed record RuntimeObservation(string Path, string Status, string? ObservedSha256);

public sealed record AssetIdentity(IReadOnlyList<AssetSource> Sources, string Output,
    string GeneratedSha256, RuntimeObservation? Runtime);

public sealed record AssetPipelineResult(
    bool Check,
    IReadOnlyList<AssetFileResult> Files,
    IReadOnlyList<AssetPipelineDiagnostic> Diagnostics)
{
    public IReadOnlyList<AssetIdentity> Inventory { get; init; } = [];

    public bool Success => Files.All(file => file.Status is "unchanged" or "written")
        && Inventory.All(entry => entry.Runtime is null or { Status: "match" });
}
