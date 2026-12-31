namespace PV.AgentGraphicDesign.Core.Language;

internal sealed record CaptureMatrix(int Version, Dictionary<string, MatrixSubject> Subjects,
    Dictionary<string, MatrixPin> Reference, Dictionary<string, MatrixPin> Actual,
    string? ReferenceRoot = null, string? ActualRoot = null);

internal sealed record MatrixSubject(Dictionary<string, MatrixSize> Sizes, string[] Themes, string[] States,
    string? Source = null, string[]? Analyze = null, MatrixStyle? Rules = null);
internal sealed record MatrixSize(int Width, int Height, MatrixRegion? Region = null);
internal sealed record MatrixRegion(int X, int Y, int Width, int Height);
internal sealed record MatrixStyle(int? Gap = null, string? Font = null, int? FontSize = null, int? Weight = null, string? Color = null);
internal sealed record MatrixPin(string File, string Sha256, MatrixStyle? Style = null);
