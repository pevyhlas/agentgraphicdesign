namespace PV.AgentGraphicDesign.Core.Language;

internal sealed record DeliveryRecipe(int Version, Dictionary<string, Plate> Inputs,
    Dictionary<string, Rendition>? Outputs = null, Board? Board = null, Dictionary<string, CapturePair>? Comparisons = null,
    string? Gallery = null);
internal sealed record Plate(string File, string Sha256, bool Screenshot = false);
internal sealed record Rendition(Placement[] Layers, int[] Widths, string Format = "png", int? Quality = null,
    int[]? Canvas = null, string? Background = null, int[]? Densities = null, string[]? Analyze = null);
internal sealed record Placement(string Input, bool Trim = false, string Fit = "contain", int Padding = 0,
    int[]? Rect = null, double[]? Focus = null);
internal sealed record Board(string[] Rows, Condition[] Columns);
internal sealed record Condition(string Key, int Size, string Background = "checker", int Zoom = 1);
internal sealed record CapturePair(string Reference, string Actual, byte Tolerance = 0, int Allow = 0);
