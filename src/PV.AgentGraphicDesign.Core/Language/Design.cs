namespace PV.AgentGraphicDesign.Core.Language;

// This is the boundary for another syntax. Neither parser objects nor engine node types cross it.
public enum ElementKind { Row, Column, Card, Text, Image }

public sealed record Element(string Key, ElementKind Kind, string Location, Element[] Children,
    string? Value = null, string? Type = null, string? Color = null, string? Padding = null,
    string? Gap = null, string? Radius = null, string? Background = null, string State = "default",
    string? Component = null, IReadOnlyDictionary<string, string>? Origins = null);

public sealed record CardStyle(string? Padding = null, string? Gap = null, string? Radius = null,
    string? Background = null, string? TitleType = null, string? TitleColor = null,
    string? BodyType = null, string? BodyColor = null);
public sealed record Component(CardStyle Defaults, Dictionary<string, CardStyle>? Variants = null);

public sealed record Design(string Theme, int Width, int Height, Element Root,
    IReadOnlyDictionary<string, Component>? Components = null, string? SystemName = null);
public sealed record Typeface(string Family, int Size, int Weight, double? LineHeight = null);
public sealed record Role(string? Type = null, string? Color = null, string? Background = null,
    string? Gap = null, string? Padding = null, string? Radius = null);
public sealed record Theme(int Version, string Name, Dictionary<string, string> Colors,
    Dictionary<string, Typeface> Type, Dictionary<string, int> Spacing, Dictionary<string, Role> Roles);
public sealed record Artwork(string File, string Sha256, int Width, int Height, string Provenance, int Border = 0);
public sealed record ChangeSet(string? Text = null, string? Asset = null, string? Type = null,
    string? Color = null, bool Inherit = false, CardStyle? Defaults = null);
public sealed record DesignEdit(string Target, ChangeSet Set);
public sealed record ThemeException(string Design, string Target, string Rule, string ThemeRevision, string Reason);
public interface IDesignSyntax
{
    Design Parse(byte[] source);
    Design Parse(byte[] source, Func<string, byte[]> system) => Parse(source);
    byte[] Edit(byte[] source, Design design, IReadOnlyList<DesignEdit> edits);
}
