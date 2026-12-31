using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;
using PV.AgentGraphicDesign.Core.Artifacts;
using PV.AgentGraphicDesign.Core.Assets;
using PV.AgentGraphicDesign.Core.Documents.Nodes;
using PV.AgentGraphicDesign.Core.Import;
using PV.AgentGraphicDesign.Core.Paths;
using PV.AgentGraphicDesign.Core.Platform;
using PV.AgentGraphicDesign.Core.Rendering;

namespace PV.AgentGraphicDesign.Core.Authoring;

/// <summary>One verified PNG snapshot. No filesystem path travels with an expanded image.</summary>
public sealed class LinkedPng
{
    private readonly byte[] _encoded;
    private readonly byte[] _rgba;
    public int Width { get; }
    public int Height { get; }
    public string Sha256 { get; }
    internal ReadOnlySpan<byte> Rgba => _rgba;

    private LinkedPng(byte[] bytes, string expectedSha256, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
        if (!Sha256.Equals(expectedSha256, StringComparison.OrdinalIgnoreCase))
            throw new DocumentEngineException("IMAGE_HASH_MISMATCH", "Linked PNG does not match the SHA-256 pin.");
        if (bytes.Length < 33)
            throw new DocumentEngineException(ArtifactDescriptorContract.PngInvalid, "Truncated PNG.");
        Width = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16));
        Height = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20));
        long start = Stopwatch.GetTimestamp();
        void Check()
        {
            ct.ThrowIfCancellationRequested();
            if (Stopwatch.GetElapsedTime(start) > TimeSpan.FromSeconds(10))
                throw Limit();
        }
        PngStructure.ValidateBounded(bytes, Width, Height, ct, Check, SvgResourcePolicy.MaxDecodedImageBytes);
        _rgba = PngRgbaVerifier.DecodeOwned(bytes, Width, Height, Check, size =>
        {
            if (size > 17 * 1024 * 1024)
                throw Limit();
        }).Rgba;
        _encoded = bytes;
    }

    public static LinkedPng FromBytes(ReadOnlySpan<byte> png, string expectedSha256, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (png.Length > SvgResourcePolicy.MaxDecodedImageBytes)
            throw Limit();
        return new LinkedPng(png.ToArray(), expectedSha256, ct);
    }

    public static LinkedPng Load(string projectDirectory, string relativePath, string expectedSha256,
        CancellationToken ct = default) => Load(projectDirectory, relativePath, expectedSha256, ct, new AssetPathPolicy());

    internal static LinkedPng Load(string projectDirectory, string relativePath, string expectedSha256,
        CancellationToken ct, AssetPathPolicy paths)
    {
        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(projectDirectory) || string.IsNullOrWhiteSpace(relativePath)
            || !relativePath.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            throw new DocumentEngineException(EngineErrors.InvalidArguments, "Specify a project and relative PNG path.");
        var platform = PlatformProfile.Current;
        if (!platform.GateAdmits(PlatformCapability.AssetPipeline))
            throw platform.Refusal(PlatformCapability.AssetPipeline);
        byte[] bytes;
        try
        {
            var path = AssetPaths.Resolve(PlatformPaths.FullPath(projectDirectory), relativePath);
            AssetPaths.Inspect(path, false, true, PlatformCapability.AssetPipeline, ct);
            paths.Check(path, ct);
            using var input = File.OpenRead(path);
            long length = input.Length;
            if (length > SvgResourcePolicy.MaxDecodedImageBytes)
                throw Limit();
            bytes = new byte[(int)length];
            input.ReadExactly(bytes);
            if (input.ReadByte() != -1)
                throw new IOException();
        }
        catch (DocumentEngineException error) when (error.Code is EngineErrors.PathEscape or EngineErrors.DocumentNotFound)
        {
            throw new DocumentEngineException(error.Code, "Missing or unsafe linked PNG path.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new DocumentEngineException(EngineErrors.StoreUnavailable, "Cannot read linked PNG.");
        }
        return new LinkedPng(bytes, expectedSha256, ct);
    }

    public ImageNode Embed(Guid id) => Embed(id, Width, Height, _encoded);

    /// <summary>Independent copy for seam checks and other in-memory analysis.</summary>
    public RgbaImage CopyPixels() => new(Width, Height, _rgba.ToArray());

    internal static ImageNode Embed(Guid id, int width, int height, byte[] png)
    {
        if (id == Guid.Empty)
            throw new DocumentEngineException(EngineErrors.InvalidId, "An image needs a nonempty ID.");
        if (png.Length > SvgResourcePolicy.MaxDecodedImageBytes)
            throw Limit();
        string uri = "data:image/png;base64," + Convert.ToBase64String(png);
        if (!SvgResourcePolicy.TryDecodeDataImage(uri, out var checkedBytes, out var info, out _)
            || info.Width != width || info.Height != height || !png.AsSpan().SequenceEqual(checkedBytes))
            throw new DocumentEngineException(EngineErrors.InvalidProperty, "PNG cannot be embedded at the requested dimensions.");
        return new ImageNode
        {
            Id = id,
            Width = width,
            Height = height,
            Src = uri
        };
    }

    private static DocumentEngineException Limit() =>
        new(EngineErrors.ResourceLimit, "Linked PNG exceeds the image or decode budget.");
}
