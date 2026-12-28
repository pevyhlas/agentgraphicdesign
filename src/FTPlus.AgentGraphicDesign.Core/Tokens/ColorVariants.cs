using FTPlus.AgentGraphicDesign.Core.Authoring;
using FTPlus.AgentGraphicDesign.Core.Documents;
using FTPlus.AgentGraphicDesign.Core.Documents.Nodes;
using FTPlus.AgentGraphicDesign.Core.Lint;
using FTPlus.AgentGraphicDesign.Core.Serialization;

namespace FTPlus.AgentGraphicDesign.Core.Tokens;

/// <summary>Mix toward black (-1) or white (+1) in sRGB, then multiply alpha by Opacity.</summary>
public sealed record ColorVariant(string Name, double Mix = 0, double Opacity = 1);

public sealed partial class TokenService
{
    public const int MaxColorVariants = 256;

    /// <summary>Capture a token's current literal color in a format 1 gradient stop.</summary>
    public GradientStop CreateGradientStop(Document document, string tokenName, double offset, double opacity = 1)
    {
        ArgumentNullException.ThrowIfNull(document);
        ValidateTokenName(tokenName);
        if (!double.IsFinite(offset) || offset is < 0 or > 1 ||
            !double.IsFinite(opacity) || opacity is < 0 or > 1)
            throw InvalidProperty("Gradient offset and opacity must be in [0,1]");
        lock (DocumentSynchronization.For(document))
        {
            DocumentSynchronization.EnsureSupportedVersion(document);
            var resolved = ResolveColorRefWithDiagnostics(document, $"{{{tokenName}}}");
            if (!resolved.Success)
                throw new DocumentEngineException(resolved.ErrorCode!, resolved.ErrorMessage!);
            if (!DocumentLimits.IsValidColor(resolved.Value))
                throw InvalidProperty("Gradient stop token must resolve to a literal color");
            return new GradientStop { Offset = offset, Color = resolved.Value!, Opacity = opacity };
        }
    }

    /// <summary>
    /// Create an independent canonical document with literal replacements for existing
    /// color tokens. Preserve ids and all other tokens, including references to these colors.
    /// </summary>
    public Document CreateColorVariant(Document document, IReadOnlyDictionary<string, string> replacements)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(replacements);
        if (replacements.Count is < 1 or > MaxColorVariants)
            throw InvalidProperty($"Supply 1 to {MaxColorVariants} color replacements");

        Document copy;
        lock (DocumentSynchronization.For(document))
        {
            DocumentSynchronization.EnsureSupportedVersion(document);
            AuthoringBounds.Check(document.Root);
            copy = DocumentSerializer.Deserialize(DocumentSerializer.Serialize(document))!;
        }
        var changed = false;
        foreach (var (name, value) in replacements.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            ValidateTokenName(name);
            if (copy.Tokens?.Colors?.TryGetValue(name, out var previous) != true)
                throw new DocumentEngineException("TOKEN_NOT_FOUND", $"Color token '{name}' was not found");
            if (!DocumentLimits.IsValidColor(value))
                throw InvalidProperty($"Replacement for '{name}' must be a literal color");
            changed |= previous != value;
            copy.Tokens.Colors[name] = value;
        }
        if (changed)
            DocumentSynchronization.IncrementRevision(copy);
        return copy;
    }

    /// <summary>
    /// Materialize a set of literal colors from one resolved color token. An identical
    /// destination is a no-op; replacing a different value requires explicit opt-in.
    /// </summary>
    public IReadOnlyDictionary<string, string> GenerateColorVariants(Document document, string sourceName,
        IReadOnlyList<ColorVariant> variants, bool overwrite = false)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(variants);
        if (variants.Count is < 1 or > MaxColorVariants)
            throw InvalidProperty($"Supply 1 to {MaxColorVariants} color variants");

        lock (DocumentSynchronization.For(document))
        {
            DocumentSynchronization.EnsureSupportedVersion(document);
            ValidateTokenName(sourceName);
            var source = ResolveColorRefWithDiagnostics(document, $"{{{sourceName}}}");
            if (!source.Success)
                throw new DocumentEngineException(source.ErrorCode!, source.ErrorMessage!);
            if (!SrgbColor.TryParse(source.Value, out var color))
                throw InvalidProperty("Variant source must resolve to a color");

            var colors = document.Tokens!.Colors!;
            var generated = new SortedDictionary<string, string>(StringComparer.Ordinal);
            var names = new HashSet<string>(colors.Comparer) { sourceName };
            var staged = new Dictionary<string, string>(colors, colors.Comparer);
            var changed = false;
            foreach (var variant in variants)
            {
                ArgumentNullException.ThrowIfNull(variant);
                ValidateTokenName(variant.Name);
                if (!double.IsFinite(variant.Mix) || variant.Mix is < -1 or > 1 ||
                    !double.IsFinite(variant.Opacity) || variant.Opacity is < 0 or > 1)
                    throw InvalidProperty("Mix must be in [-1,1] and opacity in [0,1]");

                double Mix(double channel) => variant.Mix >= 0
                    ? channel + (1 - channel) * variant.Mix
                    : channel * (1 + variant.Mix);
                var value = new SrgbColor(Mix(color.R), Mix(color.G), Mix(color.B),
                    color.A * variant.Opacity).ToHex();
                if (!names.Add(variant.Name))
                    throw InvalidProperty("Variant names must be distinct from each other and the source");
                generated.Add(variant.Name, value);
                if (staged.TryGetValue(variant.Name, out var existing))
                {
                    if (existing == value)
                        continue;
                    if (!overwrite)
                        throw InvalidProperty($"Color token '{variant.Name}' already exists");
                }
                staged[variant.Name] = value;
                changed = true;
            }

            if (staged.Count > DocumentLimits.MaxDesignTokensPerCategory)
                throw new DocumentEngineException(EngineErrors.ResourceLimit, "Too many color tokens");
            if (changed)
            {
                // Overwriting an alias dependency would silently change the source on the next run.
                var preview = new Document { Tokens = new DesignTokens { Colors = staged } };
                if (ResolveColorRefWithDiagnostics(preview, $"{{{sourceName}}}").Value != source.Value)
                    throw InvalidProperty("A variant cannot change its own source through an alias");
                DocumentSynchronization.EnsureCanMutate(document);
                document.Tokens.Colors = staged;
                DocumentSynchronization.IncrementRevision(document);
            }
            return generated;
        }
    }
}
