using System.Text;
using PV.AgentGraphicDesign.Core.Assets;
using PV.AgentGraphicDesign.Core.Language;
using static PV.AgentGraphicDesign.Core.Compiler.DesignCompiler;

namespace PV.AgentGraphicDesign.Core.Compiler;

internal static class FilmText
{
    internal static void Validate(FilmCaption[]? captions, int length)
    {
        if (captions?.Length > 128) throw AssetManifest.Limit("captions", 128);
        int end = 0;
        foreach (var cue in captions ?? [])
        {
            if (cue == null || cue.Start < end || cue.Length < 1 || cue.Start > length - cue.Length ||
                string.IsNullOrWhiteSpace(cue.Text) || cue.Text.Length > 240 ||
                cue.Text.Any(c => char.IsControl(c) || c is '<' or '>' or '&' or '\u2028' or '\u2029'))
                throw Invalid("Use ordered disjoint caption intervals within the film and 1..240 plain characters without markup, &, < or >.");
            end = cue.Start + cue.Length;
        }
    }

    internal static byte[] WebVtt(FilmPlan plan)
    {
        var text = new StringBuilder("WEBVTT\n\n");
        int first = plan.Frames[0].Frame, end = first + plan.Frames.Length, fps = plan.Source.Fps;
        string Stamp(int frame)
        {
            int ms = ((frame - first) * 1000 + fps / 2) / fps;
            return FormattableString.Invariant($"{ms / 3600000:D2}:{ms / 60000 % 60:D2}:{ms / 1000 % 60:D2}.{ms % 1000:D3}");
        }
        foreach (var cue in plan.Source.Captions ?? [])
        {
            int left = Math.Max(first, cue.Start), right = Math.Min(end, cue.Start + cue.Length);
            if (left >= right) continue;
            text.Append(Stamp(left)).Append(" --> ").Append(Stamp(right)).Append('\n').Append(cue.Text).Append("\n\n");
        }
        return Encoding.UTF8.GetBytes(text.ToString());
    }
}
