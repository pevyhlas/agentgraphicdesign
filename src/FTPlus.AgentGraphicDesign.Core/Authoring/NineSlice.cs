using System.Security.Cryptography;
using FTPlus.AgentGraphicDesign.Core.Documents.Nodes;
using FTPlus.AgentGraphicDesign.Core.Import;
using FTPlus.AgentGraphicDesign.Core.Pixels;

namespace FTPlus.AgentGraphicDesign.Core.Authoring;

public enum NineSliceMode { Stretch, Tile }

/// <summary>Fixed pixel insets; the middle bands stretch by nearest sample or repeat from their start.</summary>
public readonly record struct NineSlice(int Left, int Top, int Right, int Bottom)
{
    public ImageNode Expand(LinkedPng source, Guid id, int width, int height,
        NineSliceMode mode = NineSliceMode.Stretch, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ct.ThrowIfCancellationRequested();
        if (id == Guid.Empty)
            throw new DocumentEngineException(EngineErrors.InvalidId, "An image needs a nonempty ID.");
        if (mode is not (NineSliceMode.Stretch or NineSliceMode.Tile))
            throw new DocumentEngineException(EngineErrors.InvalidArguments, "Unknown nine-slice mode.");
        if (width <= 0 || height <= 0 || Left < 0 || Top < 0 || Right < 0 || Bottom < 0
            || (long)Left + Right >= source.Width || (long)Top + Bottom >= source.Height
            || (long)Left + Right > width || (long)Top + Bottom > height)
            throw new DocumentEngineException(EngineErrors.InvalidDimensions,
                "Insets must leave a source center and fit the output.");
        if (width > NativePixelFormat.MaxAxis || height > NativePixelFormat.MaxAxis
            || (long)width * height > NativePixelFormat.MaxArea)
            throw new DocumentEngineException(EngineErrors.ResourceLimit, "Nine-slice output exceeds pixel limits.");

        var xs = Axis(source.Width, width, Left, Right, mode);
        var ys = Axis(source.Height, height, Top, Bottom, mode);
        var rgba = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            ct.ThrowIfCancellationRequested();
            var row = source.Rgba.Slice(ys[y] * source.Width * 4, source.Width * 4);
            for (int x = 0; x < width; x++)
                row.Slice(xs[x] * 4, 4).CopyTo(rgba.AsSpan((y * width + x) * 4));
        }

        // Use the existing single-layer compositor and bounded PNG encoder, entirely in memory.
        try
        {
            var payload = NativePixelFormat.FramePayload(1, width, height, rgba, ct.ThrowIfCancellationRequested);
            var digest = SHA256.HashData(payload);
            var key = Convert.ToHexStringLower(digest);
            var layer = new PixelLayerInfo(new Guid(digest.AsSpan(0, 16)), "Slice", true, 1m, key, null);
            var canvas = new NativePixelDocument(id, 1, "Slice", width, height, [layer]);
            var png = NativePixelRenderer.Encode(canvas, new Dictionary<string, byte[]> { [key] = payload },
                new PixelRect(0, 0, width, height), SvgResourcePolicy.MaxDecodedImageBytes, ct.ThrowIfCancellationRequested);
            return LinkedPng.Embed(id, width, height, png.Data);
        }
        catch (NativePixelException error)
        {
            throw new DocumentEngineException(error.Code, error.Message);
        }
    }

    private static int[] Axis(int source, int target, int leading, int trailing, NineSliceMode mode)
    {
        int from = source - leading - trailing;
        int to = target - leading - trailing;
        var map = new int[target];
        for (int i = 0; i < leading; i++)
            map[i] = i;
        for (int i = 0; i < to; i++)
            map[leading + i] = leading + (mode == NineSliceMode.Tile ? i % from : (2 * i + 1) * from / (2 * to));
        for (int i = 1; i <= trailing; i++)
            map[target - i] = source - i;
        return map;
    }
}
