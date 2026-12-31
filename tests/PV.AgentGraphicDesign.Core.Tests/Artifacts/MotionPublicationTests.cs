using PV.AgentGraphicDesign.Core.Compiler;
using PV.AgentGraphicDesign.Core.Motion;
using Xunit;

namespace PV.AgentGraphicDesign.Core.Tests.Artifacts;

[Collection("Artifact verification")]
public sealed class MotionPublicationTests
{
    [Fact]
    public void IncorrectSheetCoordinateCannotPublishAVerifiedStill()
    {
        var root = Directory.CreateTempSubdirectory("agd-map-");
        try { Verify(root, rgb: false); }
        finally { root.Delete(true); }
    }

    [Fact]
    public void OpaqueRgbScreenshotCannotReplaceAVerifiedRgbaSheet()
    {
        var root = Directory.CreateTempSubdirectory("agd-rgb-");
        try { Verify(root, rgb: true); }
        finally { root.Delete(true); }
    }

    private static void Verify(DirectoryInfo root, bool rgb)
    {
        var output = Path.Combine(root.FullName, "result");
        var frame = new Exposure("a", "dim", 1, [0, 0]);
        var clip = new Clip("idle", "front", "normal", true, [frame]);
        var art = new Illustration(1, "dim", 1, 1, [new("dot", "rect", [0, 0, 1, 1], "#FFFFFFFF")]);
        var sprite = new Sprite(1, "pulse", 60, [art], [clip]);
        var pixels = PaintEngine.Draw(art, default);
        var digest = DesignCompiler.Hash(pixels);
        var map = new
        {
            sprite.Key,
            art.Width,
            art.Height,
            clip = clip.Key,
            clip.Direction,
            clip.Variant,
            clip.Loop,
            sprite.TicksPerSecond,
            timeline = new[] { new { frame.Key, frame.Cel, tick = 0, frame.Ticks, frame.Pivot, x = rgb ? 0 : 1, y = 0, rgbaSha256 = digest } }
        };
        var sheet = rgb
            ? PngRgbaVerifierTests.Screenshot(1, 1, Convert.FromHexString("789c63f8ffff3f0005fe02fe"))
            : PaintEngine.Png(1, 1, pixels, default);
        var error = Assert.Throws<DocumentEngineException>(() => MotionService.Publish(output, sprite, clip,
            [frame], new() { ["dim"] = pixels }, sheet, map, digest, true, default));
        if (OperatingSystem.IsLinux() && System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.X64)
        {
            if (rgb) Assert.Equal("ARTIFACT_PROFILE_UNSUPPORTED", error.Code);
            else Assert.Contains("mismatch at a", error.Message);
        }
        Assert.Empty(root.EnumerateFileSystemInfos());
    }
}
