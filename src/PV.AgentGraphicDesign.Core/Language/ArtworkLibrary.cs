using System.Text.Json;

namespace PV.AgentGraphicDesign.Core.Language;

// The flat fields keep libraries emitted by `link` usable as-is. Theme pins are leaves.
internal sealed record ArtworkEntry(string File, string Sha256, int Width, int Height, string Provenance,
    int Border = 0)
{
    // Omission means no overrides. Strict nullable checks reject explicit null.
    public Dictionary<string, Artwork> Themes { get; init; } = [];
    internal Artwork Default => new(File, Sha256, Width, Height, Provenance, Border);
}

public sealed partial class JsonSyntax
{
    internal const int LibraryLimit = 65536;

    internal static Dictionary<string, ArtworkEntry> ParseLibrary(byte[] source)
    {
        if (source.Length > LibraryLimit) throw new JsonException("Artwork library exceeds 64 KiB.");
        var entries = JsonSerializer.Deserialize<Dictionary<string, ArtworkEntry>>(source, Strict)
            ?? throw new JsonException("Expected an artwork map.");
        foreach (var (name, entry) in entries)
        {
            Name(name, "artwork");
            if (entry == null || entry.Themes.Count > 8 ||
                entry.Themes.Any(pair => !Key().IsMatch(pair.Key) || pair.Value == null))
                throw new JsonException($"Expected an artwork pin with up to eight named themes at {name}.");
        }
        return entries;
    }

    internal static byte[] ReplacePin(byte[] source, string key, string? theme, Artwork pin)
    {
        var path = "/" + key;
        var changes = new Dictionary<string, byte[]>();
        var additions = new Dictionary<string, byte[]>();
        if (theme != null)
            changes.Add($"{path}/themes/{theme}", JsonSerializer.SerializeToUtf8Bytes(pin, Strict));
        else
        {
            // Replace the default's fields in place, even when themes is interleaved.
            using var json = JsonDocument.Parse(source);
            var entry = json.RootElement.GetProperty(key);
            foreach (var field in JsonSerializer.SerializeToElement(pin, Strict).EnumerateObject())
            {
                if (field.NameEquals("border") && !entry.TryGetProperty("border", out _))
                {
                    if (pin.Border != 0) additions.Add(path, System.Text.Encoding.UTF8.GetBytes(",\"border\":" + field.Value.GetRawText()));
                }
                else changes.Add(path + "/" + field.Name, JsonSerializer.SerializeToUtf8Bytes(field.Value));
            }
        }
        return ReplaceValues(source, changes, additions);
    }
}
