using FTPlus.AgentGraphicDesign.Core.Authoring;
using FTPlus.AgentGraphicDesign.Core.Rendering;
using FTPlus.AgentGraphicDesign.Core.Tests.Pixels;
using Xunit;

namespace FTPlus.AgentGraphicDesign.Core.Tests.Rendering;

public sealed class NineSliceSeamTests
{
    [Fact]
    public void LinkedSourceWithNoBordersStillChecksBothTileAxes()
    {
        var png = StillImportFixture.Png(2, 1, [1, 2, 3, 255, 7, 2, 3, 255]);
        var texture = LinkedPng.FromBytes(png, StillImportFixture.Hash(png));
        var result = NineSliceSeams.Validate(texture, new NineSlice(), NineSliceMode.Tile);
        Assert.Equal(new SeamMeasurement("repeatX", 1, 1, 6, 0), result.Seams[0]);
        Assert.Equal(new SeamMeasurement("repeatY", 2, 0, 0, 0), result.Seams[1]);
        Assert.False(NineSliceSeams.Validate(texture, new NineSlice()).Passed);
    }

    [Fact]
    public void RepeatingBandsCheckOppositeEndsIncludingBorders()
    {
        var data = new byte[6 * 5 * 4];
        for (var y = 0; y < 5; y++)
        {
            for (var x = 0; x < 6; x++)
            {
                var index = (6 * y + x) * 4;
                data[index] = (byte)(x < 3 ? 0 : 20);
                data[index + 1] = (byte)(y < 3 ? 0 : 8);
                data[index + 3] = 255;
            }
        }
        var image = new RgbaImage(6, 5, data);
        Assert.True(NineSliceSeams.Validate(image, 1, 1, 2, 1).Passed);
        var result = NineSliceSeams.Validate(image, 1, 1, 2, 1, 8, true, true);
        Assert.False(result.Passed);
        Assert.Equal(new SeamMeasurement("repeatX", 5, 5, 20, 0), result.Seams[4]);
        Assert.Equal(new SeamMeasurement("repeatY", 6, 0, 8, 0), result.Seams[5]);
    }

    [Fact]
    public void TransparentRgbIsIgnoredButAlphaBreaksAreLocated()
    {
        var data = new byte[4 * 4 * 4];
        data[32] = 255;
        var image = new RgbaImage(4, 4, data);
        Assert.True(NineSliceSeams.Validate(image, 1, 1, 1, 1).Passed);
        data[35] = 128;
        var result = NineSliceSeams.Validate(image, 1, 1, 1, 1);
        Assert.Equal(new SeamMeasurement("left", 4, 1, 128, 2), result.Seams[0]);
        Assert.Throws<ArgumentException>(() => NineSliceSeams.Validate(image, int.MaxValue, 1, 1, 1));
        Assert.Throws<ArgumentException>(() => NineSliceSeams.Validate(image, 1, 2, 1, 2));
    }
}
