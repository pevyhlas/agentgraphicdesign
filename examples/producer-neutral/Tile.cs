#:property PublishAot=false
#:property RestorePackagesWithLockFile=false

using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

if (args.Length != 1 || Path.Exists(args[0]))
{
    Console.Error.WriteLine("Usage: dotnet run --file Tile.cs -- <new-bundle-directory>");
    return 1;
}

const int size = 32;
byte[] png = RenderTile();
string sha256 = Convert.ToHexStringLower(SHA256.HashData(png));
var descriptor = new
{
    schema = "agd.provided-artifact",
    version = 1,
    profile = "png8-rgba-srgb-straight-fixed-canvas-v1",
    assetId = "beveled-tile",
    canvas = new { width = size, height = size, coordinates = "top-left-pixel-edges-x-right-y-down" },
    cropOrigin = new { x = 0, y = 0 },
    files = new[] { new { sha256, path = "tile.png", byteLength = png.Length } },
    still = new { name = "tile", fileSha256 = sha256, pivot = new { x = size / 2, y = size / 2 } },
    provenance = new { producer = new { id = "tile-example", version = "1" } }
};

Directory.CreateDirectory(args[0]);
File.WriteAllBytes(Path.Combine(args[0], "tile.png"), png);
File.WriteAllBytes(Path.Combine(args[0], "artifact.json"), JsonSerializer.SerializeToUtf8Bytes(descriptor));
return 0;

static byte[] RenderTile()
{
    // Each scanline starts with a zero (PNG filter None). Leave a transparent border.
    const int stride = 1 + 4 * size;
    byte[] rows = new byte[size * stride];
    for (int y = 2; y < size - 2; y++)
    {
        for (int x = 2; x < size - 2; x++)
        {
            int right = size - 1 - x, bottom = size - 1 - y;
            int edge = Math.Min(Math.Min(x, y), Math.Min(right, bottom));
            int light = edge >= 5 ? 0 : edge == y ? 60 : edge == x ? 30 : edge == right ? -30 : -55;
            int i = y * stride + 1 + 4 * x;
            rows[i] = (byte)(64 + light);
            rows[i + 1] = (byte)(160 + light);
            rows[i + 2] = (byte)(180 + light);
            rows[i + 3] = 255;
        }
    }

    using var png = new MemoryStream();
    png.Write([137, 80, 78, 71, 13, 10, 26, 10]);
    // Big-endian dimensions (both fit in one byte), RGBA8, noninterlaced.
    Chunk(png, "IHDR"u8, [0, 0, 0, size, 0, 0, 0, size, 8, 6, 0, 0, 0]);
    Chunk(png, "sRGB"u8, [0]);
    using var data = new MemoryStream();
    using (var zlib = new ZLibStream(data, CompressionLevel.NoCompression, leaveOpen: true))
    {
        zlib.Write(rows);
    }
    Chunk(png, "IDAT"u8, data.ToArray());
    Chunk(png, "IEND"u8, []);
    return png.ToArray();
}

static void Chunk(Stream output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
{
    byte[] body = [.. type, .. data];
    uint crc = uint.MaxValue;
    foreach (byte value in body)
    {
        crc ^= value;
        for (int bit = 0; bit < 8; bit++)
        {
            crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0u : 0xedb88320u);
        }
    }
    Span<byte> word = stackalloc byte[4];
    BinaryPrimitives.WriteInt32BigEndian(word, data.Length);
    output.Write(word);
    output.Write(body);
    BinaryPrimitives.WriteUInt32BigEndian(word, ~crc);
    output.Write(word);
}
