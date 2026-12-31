using System.Text;
using PV.AgentGraphicDesign.Core.Assets;

namespace PV.AgentGraphicDesign.Core.Rendering;

/// <summary>Single RIFF AVI. Offsets in idx1 are relative to the movi FOURCC.</summary>
internal sealed class MotionJpeg : IDisposable
{
    private readonly BinaryWriter _writer;
    private readonly List<(string Id, int Offset, int Size)> _chunks = [];
    private readonly byte[]? _wave;
    private readonly int _stride;
    private int _written;
    private readonly long _movie;
    private readonly long _riff;
    private readonly int _frames;
    internal const int Limit = 1 << 30;

    internal MotionJpeg(Stream stream, int width, int height, int fps, int frames, byte[]? wave)
    {
        _writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        _frames = frames;
        _wave = wave;
        _stride = 96000 / fps;
        _riff = Begin("RIFF");
        Code("AVI ");
        var header = StartList("hdrl");
        var main = Begin("avih");
        var buffer = width * height * 3 + 65536;
        Words(1000000 / fps, buffer * fps + (wave == null ? 0 : 96000), 0, 0x10, frames, 0,
            wave == null ? 1 : 2, wave == null ? buffer : Math.Max(buffer, _stride), width, height, 0, 0, 0, 0);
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
        if (wave != null)
        {
            var sound = StartList("strl");
            var timing = Begin("strh");
            Code("auds");
            Words(0, 0, 0, 0, 1, 48000, 0, frames * (_stride / 2), _stride, -1, 2, 0, 0);
            End(timing);
            var pcm = Begin("strf");
            _writer.Write(wave.AsSpan(20, 16));
            End(pcm);
            End(sound);
        }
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
        Chunk("00dc", jpeg);
        if (_wave != null) Chunk("01wb", _wave.AsSpan(44 + _stride * _written, _stride));
        _written++;
    }

    private void Chunk(string id, ReadOnlySpan<byte> data)
    {
        var position = _writer.BaseStream.Position;
        if (position + data.Length + 32L * _frames + 32 > Limit)
            throw AssetManifest.Limit("AVI bytes", Limit);
        _chunks.Add((id, checked((int)(position - _movie)), data.Length));
        Code(id);
        _writer.Write(data.Length);
        _writer.Write(data);
        if ((data.Length & 1) != 0) _writer.Write((byte)0);
    }

    internal void Complete()
    {
        if (_written != _frames) throw new InvalidDataException("Incomplete AVI.");
        End(_movie);
        var index = Begin("idx1");
        foreach (var (id, offset, size) in _chunks)
        {
            Code(id);
            Words(0x10, offset, size);
        }
        End(index);
        End(_riff);
        _writer.Flush();
    }

    public void Dispose() => _writer.Dispose();
}
