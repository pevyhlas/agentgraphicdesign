using System.ComponentModel;
using PV.AgentGraphicDesign.Core;
using PV.AgentGraphicDesign.Core.Pixels;
using PV.AgentGraphicDesign.Core.Platform;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace PV.AgentGraphicDesign.Mcp.Tools;

/// <summary>Small, I/O-free discovery over executable registrations and Core's platform registry.</summary>
[McpServerToolType]
public sealed class CapabilitiesTools(PathConfinement confinement)
{
    [McpServerTool(Title = "Get Capabilities", ReadOnly = true)]
    [Description("Discover this executable's version, working directory, platform qualification, formats, supported domains, limits and CLI-only batch operations before authoring")]
    public CallToolResult GetCapabilities() => ToolResult.Success(new
    {
        version = Program.GetVersion(),
        workingDirectory = confinement.WorkingDirectory,
        platform = PlatformProfile.Current.ToCapabilitiesJson(),
        tools = Program.GetToolNames().ToArray(),
        templates = DocumentTemplates.All.Select(template => template.Id).ToArray(),
        formats = new { vector = 1, nativePixels = 1, providedArtifact = 1, semanticDesign = 1, artwork = 1, sprite = 1, project = 1, designSystem = 1, delivery = 1, workflow = 1, matrix = 1, film = 1, layoutGallery = 1 },
        guide = new { action = "guide", target = "index" },
        contactSheet = new
        {
            references = "refs",
            nodeCrops = true,
            matrix = true,
            maxGridReferences = Core.Rendering.ContactSheetLayout.MaxEntries,
            maxMatrixReferences = Core.Rendering.MatrixSheet.MaxReferences,
            maxConditions = Core.Rendering.MatrixSheet.MaxConditions,
            maxCells = Core.Rendering.ContactSheetLayout.MaxEntries,
            maxInlineSide = Core.Rendering.ReviewSheets.InlineLimit
        },
        domains = new
        {
            vector = true,
            layeredStillPixels = true,
            animation = PlatformProfile.Current.GateAdmits(PlatformCapability.NativePixels),
            sharedIllustrations = PlatformProfile.Current.GateAdmits(PlatformCapability.NativePixels),
            proceduralArtwork = PlatformProfile.Current.GateAdmits(PlatformCapability.NativePixels),
            projectBuild = PlatformProfile.Current.GateAdmits(PlatformCapability.AssetPipeline),
            assetWorkflow = PlatformProfile.Current.GateAdmits(PlatformCapability.AssetPipeline),
            captureReview = PlatformProfile.Current.GateAdmits(PlatformCapability.AssetPipeline),
            layoutGallery = PlatformProfile.Current.GateAdmits(PlatformCapability.AssetPipeline),
            delivery = PlatformProfile.Current.GateAdmits(PlatformCapability.AssetPipeline),
            tiles = false,
            providedArtifactAdmission = false,
            nativeImageImport = true,
            blenderExecution = false
        },
        cliOnly = new[] { "assets build", "assets check", "sprite" },
        nativeStillImport = new
        {
            profile = NativeImportRecord.LimitsProfile,
            decoderProfile = NativeImportRecord.DecoderProfile,
            interpretationProfile = NativeImportRecord.InterpretationProfile,
            execution = "managed-in-process",
            filesystemTrust = "trusted-quiescent-local",
            maxFiles = 1,
            maxMetadataBytes = 1_048_576,
            maxEncodedBytes = NativeStillInput.MaxEncodedBytes,
            maxDimension = 8192,
            maxPixels = 4_194_304,
            maxReservationBytes = NativeOperationScope.MaxReservationBytes,
            cooperativeDeadlineSeconds = 60,
            admitted = false,
            provenanceVerified = false
        },
        limits = new { patchOperations = 500, stdioMessageBytes = Core.Wire.AgdWireParser.MaxMessageBytes, nodePage = 1000, nodeScan = NodePageQuery.MaxScannedNodes, defaultPreviewLongestEdge = 512, explicitPreviewDimension = 2048 },
        resources = Program.GetResourceUris().Select(r => r.Uri).ToArray()
    });
}
