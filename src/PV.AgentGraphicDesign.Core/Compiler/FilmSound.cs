using System.Buffers.Binary;
using PV.AgentGraphicDesign.Core.Assets;
using PV.AgentGraphicDesign.Core.Language;
using static PV.AgentGraphicDesign.Core.Compiler.DesignCompiler;

namespace PV.AgentGraphicDesign.Core.Compiler;

/// <summary>One mono track. Round each scaled cue to nearest, ties away from zero, then sum.</summary>
internal static class FilmSound
{
    internal static Film Bind(Film film, int count)
    {
        var tracks = film.Tracks ?? [];
        if (film.Tracks != null && (!film.Mix || tracks.Count is < 1 or > 16))
            throw Invalid("Use 1..16 named tracks with mix:true.");
        foreach (var (name, track) in tracks)
        {
            if (!JsonSyntax.Key().IsMatch(name) || track == null || track.Gain is < 0 or > 2000 ||
                track.Envelope?.Length is 0 or > 32 || film.Audio?.Any(c => c?.Track == name) != true)
                throw Invalid("Use each track with a cue, gain 0..2000 and up to 32 envelope keys.");
            int last = -1;
            foreach (var key in track.Envelope ?? [])
            {
                if (key == null || key.Frame <= last || key.Frame >= count || key.Gain is < 0 or > 2000)
                    throw Invalid("Use increasing envelope frames with gain 0..2000.");
                last = key.Frame;
            }
        }
        return film with
        {
            Audio = film.Audio?.Select(cue =>
            {
                if (cue == null || cue.Track != null && !tracks.ContainsKey(cue.Track)) throw Invalid("Unknown audio track or missing cue.");
                if (cue.Shot == null) return cue;
                int start = 0;
                foreach (var shot in film.Shots)
                {
                    if (shot.Key == cue.Shot && cue.Start >= 0 && cue.Start < shot.Length)
                        return cue with { Start = start + cue.Start };
                    start += shot.Length;
                }
                throw Invalid("Place each synchronized cue within its named shot.");
            }).ToArray()
        };
    }

    internal static byte[]? Track(FilmPlan plan, Func<FilmPin, byte[]?> read, CancellationToken ct)
    {
        var film = plan.Source;
        if (film.Audio is not { Length: > 0 } cues) return null;
        int stride = 96000 / film.Fps;
        int length = film.Shots.Sum(s => s.Length) * stride;
        if (length > 11520000) throw AssetManifest.Limit("film audio seconds", 120);
        var track = new byte[length];
        var mix = film.Mix ? new int[length / 2] : null;
        long remaining = 24_000_000;
        int end = 0;
        foreach (var cue in cues.OrderBy(c => c.Start))
        {
            var input = read(cue.Sound) ?? throw Invalid($"Missing audio cue {cue.Key}.");
            int size = input.Length - 44;
            if (size <= 0 || size % 2 != 0 || !input.AsSpan(0, 44).SequenceEqual(Header(size)))
                throw Invalid($"{cue.Key}: use canonical 44-byte WAV header, mono 48 kHz PCM16 and nonempty data.");
            int offset = cue.Start * stride;
            if (mix == null && offset < end || size > length - offset) throw Invalid($"{cue.Key}: audio overlaps another cue or overruns the film.");
            if ((remaining -= size / 2) < 0) throw AssetManifest.Limit("mixed samples", 24_000_000);
            if (((long)cue.FadeIn + cue.FadeOut) * stride > size) throw Invalid($"{cue.Key}: fades must fit without overlapping.");
            if (mix == null) input.AsSpan(44).CopyTo(track.AsSpan(offset));
            else Add(mix.AsSpan(offset / 2, size / 2), input.AsSpan(44), cue, stride / 2,
                cue.Track == null ? null : film.Tracks![cue.Track], ct);
            end = offset + size;
        }
        if (mix != null)
            for (int i = 0; i < mix.Length; i++)
            {
                if (i % 65536 == 0) ct.ThrowIfCancellationRequested();
                if (mix[i] is < short.MinValue or > short.MaxValue) throw Invalid($"Audio clips at sample {i}. Reduce gain.");
                BinaryPrimitives.WriteInt16LittleEndian(track.AsSpan(i * 2), (short)mix[i]);
            }
        int selected = plan.Frames.Length * stride;
        var wave = new byte[44 + selected];
        Header(selected).CopyTo(wave, 0);
        track.AsSpan(plan.Frames[0].Frame * stride, selected).CopyTo(wave.AsSpan(44));
        return wave;
    }

    private static void Add(Span<int> sums, ReadOnlySpan<byte> data, FilmCue cue, int stride, FilmTrack? bus, CancellationToken ct)
    {
        int attack = cue.FadeIn * stride, release = cue.FadeOut * stride;
        var keys = bus?.Envelope ?? [];
        int next = 0, start = 0, gain = bus?.Gain ?? 1000;
        for (int i = 0; i < sums.Length; i++)
        {
            if (i % 65536 == 0) ct.ThrowIfCancellationRequested();
            int left = sums.Length - 1 - i;
            var (p, q) = i < attack ? (i, attack - 1) : left < release ? (left, release - 1) : (1, 1);
            long scaled = (long)BinaryPrimitives.ReadInt16LittleEndian(data[(2 * i)..]) * cue.Gain * p;
            int now = cue.Start * stride + i;
            while (next < keys.Length && now >= keys[next].Frame * stride)
            {
                start = keys[next].Frame * stride;
                gain = keys[next++].Gain;
            }
            int level = gain;
            if (next < keys.Length)
            {
                int stop = keys[next].Frame * stride;
                level = (int)(((long)gain * (stop - now) + (long)keys[next].Gain * (now - start) +
                    (stop - start) / 2) / (stop - start));
            }
            scaled *= level;
            long divisor = 1_000_000L * q;
            sums[i] += Math.Sign(scaled) * (int)((Math.Abs(scaled) + divisor / 2) / divisor);
        }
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
