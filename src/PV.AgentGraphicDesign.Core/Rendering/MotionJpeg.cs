using System.Text;
using PV.AgentGraphicDesign.Core.Assets;

namespace PV.AgentGraphicDesign.Core.Rendering;

/// <summary>Single RIFF AVI. Offsets in idx1 are relative to the movi FOURCC.</summary>
internal sealed class MotionJpeg : IDisposable
{
    private readonly BinaryWriter _writer;
    private readonly List<(int Offset, int Size)> _chunks = [];
    private readonly long _movie;
    private readonly long _riff;
    private readonly int _frames;
    internal const int Limit = 1 << 30;

    internal MotionJpeg(Stream stream, int width, int height, int fps, int frames)
    {
        _writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        _frames = frames;
        _riff = Begin("RIFF");
        Code("AVI ");
        var header = StartList("hdrl");
        var main = Begin("avih");
        var buffer = width * height * 3 + 65536;
        Words(1000000 / fps, buffer * fps, 0, 0x10, frames, 0, 1, buffer, width, height, 0, 0, 0, 0);
        End(main);
        var track = StartList("strl");
        var descriptor = Begin("strh");
        Code("vids");
        Code("MJPG");
        Words(0, 0, 0, 1, fps, 0, frames, buffer, -1, 0, 0, width | (height << 16));
        End(descriptor);
        var format = Begin("strf");
        Words(40, width, height, 1 | (24 << 16));
        Code("MJPG");
        Words(width * height * 3, 0, 0, 0, 0);
        End(format);
        End(track);
        End(header);
        _movie = StartList("movi");
    }

    private void Words(params int[] values)
    {
        foreach (var value in values) _writer.Write(value);
    }
    private void Code(string value) => _writer.Write(Encoding.ASCII.GetBytes(value));
    private long Begin(string name)
    {
        Code(name);
        _writer.Write(0);
        return _writer.BaseStream.Position;
    }
    private long StartList(string type)
    {
        var offset = Begin("LIST");
        Code(type);
        return offset;
    }
    private void End(long start)
    {
        var stream = _writer.BaseStream;
        var end = stream.Position;
        stream.Position = start - 4;
        _writer.Write(checked((int)(end - start)));
        stream.Position = end;
        if ((end & 1) != 0) _writer.Write((byte)0);
    }

    internal void Append(byte[] jpeg)
    {
        var position = _writer.BaseStream.Position;
        if (position + jpeg.Length + 32L * _frames + 32 > Limit)
            throw AssetManifest.Limit("AVI bytes", Limit);
        _chunks.Add((checked((int)(position - _movie)), jpeg.Length));
        Code("00dc");
        _writer.Write(jpeg.Length);
        _writer.Write(jpeg);
        if ((jpeg.Length & 1) != 0) _writer.Write((byte)0);
    }

    internal void Complete()
    {
        if (_chunks.Count != _frames) throw new InvalidDataException("Incomplete AVI.");
        End(_movie);
        var index = Begin("idx1");
        foreach (var (offset, size) in _chunks)
        {
            Code("00dc");
            Words(0x10, offset, size);
        }
        End(index);
        End(_riff);
        _writer.Flush();
    }

    public void Dispose() => _writer.Dispose();
}
