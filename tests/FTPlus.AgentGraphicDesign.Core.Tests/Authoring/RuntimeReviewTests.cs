using FTPlus.AgentGraphicDesign.Core.Authoring;
using FTPlus.AgentGraphicDesign.Core.Pixels;
using FTPlus.AgentGraphicDesign.Core.Rendering;
using Xunit;

namespace FTPlus.AgentGraphicDesign.Core.Tests.Authoring;

public sealed class RuntimeReviewTests
{
    [Fact]
    public void SquareGridSkipsTrailingEmptySlots()
    {
        var image = new RgbaImage(8, 8, new byte[256]);
        var cells = RuntimeReview.ExtractIconGrid(image, 3);
        Assert.Equal([new PixelRect(0, 0, 4, 4), new(4, 0, 4, 4), new(0, 4, 4, 4)], cells.Select(c => c.Region));
        Assert.Throws<DocumentEngineException>(() => RuntimeReview.ExtractIconGrid(image, 5));
        Assert.Throws<DocumentEngineException>(() => RuntimeReview.ExtractIconGrid(image, 0));
    }

    [Fact]
    public void SheetCellsUseTopDownCoordinatesAndIndependentBuffers()
    {
        var pixels = new byte[6 * 3 * 4];
        pixels[7 * 4 + 3] = 255;
        pixels[5 * 4 + 3] = 3;
        var sheet = new RgbaImage(6, 3, pixels);
        PixelRect[] cells = [new(0, 0, 3, 3), new(3, 0, 3, 3)];
        var crops = RuntimeReview.Extract(sheet, cells);
        Assert.Equal(0, crops[0].BorderViolations);
        Assert.Equal(1, crops[0].VisiblePixels);
        Assert.Equal(1, crops[1].BorderViolations);
        Assert.Equal(3, crops[1].Image.Alpha(2, 0));
        Assert.Equal(0, RuntimeReview.Extract(sheet, cells, alphaThreshold: 3)[1].VisiblePixels);
        var blank = new RgbaImage(6, 3, new byte[pixels.Length]);
        var report = RuntimeReview.Compare(sheet, blank, cells, tolerance: 3);
        Assert.Equal(1, report[0].ChangedPixels);
        Assert.Equal(0, report[1].ChangedPixels);
        Assert.Equal(3, report[1].MaxChannelDelta);
        Assert.NotEqual(report[1].ActualRgbaSha256, report[1].ExpectedRgbaSha256);
        Array.Clear(pixels);
        Assert.Equal(255, crops[0].Image.Alpha(1, 1));
        Assert.Equal(EngineErrors.InvalidArguments, Assert.Throws<DocumentEngineException>(() =>
            RuntimeReview.Extract(sheet, [new(int.MaxValue, 0, 3, 3)])).Code);
        Assert.Equal(EngineErrors.ResourceLimit, Assert.Throws<DocumentEngineException>(() =>
            RuntimeReview.Compare(sheet, sheet, Enumerable.Repeat(cells[0], 257))).Code);
        Assert.Throws<DocumentEngineException>(() => RuntimeReview.Extract(sheet, cells, 2));
    }

    [Fact]
    public void ButtonPlacementInsetsBorderSpacingAndFontAreSeparateEvidence()
    {
        var button = new ComponentMetrics(new(5, 5, 80, 32), 1, new(9, 9, 24, 24), 6);
        var other = new ComponentMetrics(new(10, 5, 80, 32), 2, new(16, 9, 20, 24), 7);
        Assert.Equal(["left", "border", "gap", "iconWidth", "insetX"], RuntimeReview.CompareComponent(button, other));
        Assert.Empty(RuntimeReview.CompareComponent(button, other, 4, checkPosition: false));
        Assert.Throws<DocumentEngineException>(() => RuntimeReview.CompareComponent(button, other with { Border = -1 }));
        var font = new FontEvidence("Sans", 400, new string('a', 64));
        Assert.Equal("match", RuntimeReview.CompareFont(font, font));
        Assert.Equal("different", RuntimeReview.CompareFont(font, font with { Weight = 500 }));
        Assert.Equal("different", RuntimeReview.CompareFont(font, font with { FileSha256 = new string('b', 64) }));
        Assert.Equal("unknown", RuntimeReview.CompareFont(font, font with { FileSha256 = null }));
        Assert.Equal("fallback", RuntimeReview.CompareFont(font, font with { Fallback = true }));
        var oversized = font with { Family = new string(' ', 1025) };
        Assert.Equal(EngineErrors.ResourceLimit, Assert.Throws<DocumentEngineException>(() =>
            RuntimeReview.CompareFont(font, oversized)).Code);
        Assert.Throws<DocumentEngineException>(() => RuntimeReview.CompareFont(oversized, null));
    }
}
