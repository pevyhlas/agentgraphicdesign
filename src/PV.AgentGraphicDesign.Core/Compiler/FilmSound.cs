using System.Buffers.Binary;
using PV.AgentGraphicDesign.Core.Assets;
using PV.AgentGraphicDesign.Core.Language;
using static PV.AgentGraphicDesign.Core.Compiler.DesignCompiler;

namespace PV.AgentGraphicDesign.Core.Compiler;

/// <summary>One uncompressed mono track. No resampling, mixing or implicit trimming.</summary>
internal static class FilmSound
{
    internal static byte[]? Track(FilmPlan plan, Func<FilmPin, byte[]?> read)
    {
        var film = plan.Source;
        if (film.Audio is not { Length: > 0 } cues) return null;
        int stride = 96000 / film.Fps;
        int length = film.Shots.Sum(s => s.Length) * stride;
        if (length > 11520000) throw AssetManifest.Limit("film audio seconds", 120);
        var track = new byte[length];
        int end = 0;
        foreach (var cue in cues.OrderBy(c => c.Start))
        {
            var input = read(cue.Sound) ?? throw Invalid($"Missing audio cue {cue.Key}.");
            int size = input.Length - 44;
            if (size <= 0 || size % 2 != 0 || !input.AsSpan(0, 44).SequenceEqual(Header(size)))
                throw Invalid($"{cue.Key}: use canonical 44-byte WAV header, mono 48 kHz PCM16 and nonempty data.");
            int offset = cue.Start * stride;
            if (offset < end || size > length - offset) throw Invalid($"{cue.Key}: audio overlaps another cue or overruns the film.");
            input.AsSpan(44).CopyTo(track.AsSpan(offset));
            end = offset + size;
        }
        int selected = plan.Frames.Length * stride;
        var wave = new byte[44 + selected];
        Header(selected).CopyTo(wave, 0);
        track.AsSpan(plan.Frames[0].Frame * stride, selected).CopyTo(wave.AsSpan(44));
        return wave;
    }

    private static byte[] Header(int size)
    {
        var header = new byte[44];
        "RIFF"u8.CopyTo(header);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4), 36 + size);
        "WAVEfmt "u8.CopyTo(header.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(16), 16);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(20), 1);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(22), 1);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(24), 48000);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(28), 96000);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(32), 2);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(34), 16);
        "data"u8.CopyTo(header.AsSpan(36));
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(40), size);
        return header;
    }
}
