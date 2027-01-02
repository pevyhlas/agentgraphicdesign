using PV.AgentGraphicDesign.Core.Rendering;
using Xunit;

namespace PV.AgentGraphicDesign.Core.Tests.Rendering;

public sealed class LegibilitySamplesTests
{
    private static RgbaImage Mask(params byte[] alpha) =>
        new(alpha.Length, 1, alpha.SelectMany(a => new byte[] { 0, 0, 0, a }).ToArray());

    private static LegibilitySamples Measure(RgbaImage artwork, RgbaImage[] masks, double threshold = 3,
        double? pair = null, bool safe = false) =>
        LegibilitySamples.Measure(artwork, masks, null, masks.Select(_ => Guid.NewGuid()).ToArray(),
            LegibilitySettings.Validate(new([8], ["#ffffff"], MinContrast: threshold, MinPairContrast: pair, SafeZone: safe)), default);

    [Fact]
    public void LiteralTableAgreesWithIndependentTransferFunction()
    {
        Assert.Equal(256, LegibilityContrast.Linear.Length);
        for (var i = 0; i < 256; i++)
        {
            double c = i / 255d;
            var expected = i <= 10 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            Assert.InRange(Math.Abs(expected - LegibilityContrast.Linear[i]), 0, 1e-15);
        }
    }

    [Fact]
    public void OwnershipPrioritizesLastStrongThenLastWeakAndExcludesTransparentSamples()
    {
        var a = Mask(0, 1, 127, 128, 255, 255);
        var b = Mask(0, 0, 1, 127, 128, 0);
        var result = Measure(Mask(0, 1, 128, 191, 255, 255), [a, b]);
        Assert.Equal(Math.Round(384 / 255d, 6), result.Regions[0].Coverage);
        Assert.Equal(Math.Round(129 / 255d, 6), result.Regions[1].Coverage);
        Assert.Equal(Math.Round(129 / 1530d, 6), result.Regions[1].Fraction);
        Assert.Equal("exclusive", result.Regions[0].ColourBasis);
        Assert.Equal("overlap", result.Regions[1].ColourBasis);
        Assert.False(result.Regions[1].GroundChecked);
        Assert.Single(result.Pairs);
    }

    [Fact]
    public void ExclusiveCoreUsesCeilingAndMeanAtPlateauBeforeRounding()
    {
        var mark = new RgbaImage(3, 1, new byte[] { 255, 255, 255, 191, 255, 255, 255, 192, 0, 0, 0, 255 });
        Assert.Equal("#808080", Assert.Single(Measure(mark, [mark]).Grounds).Colour);
        var translucent = Mask(128, 96, 95, 1);
        var sample = Assert.Single(Measure(translucent, [translucent]).Grounds);
        Assert.Equal("#7f7f7f", sample.Colour);
        Assert.Equal(4.004107, sample.Ratio);
    }

    [Theory]
    [InlineData(0, 21, 21, false)]
    [InlineData(255, 1, 3, true)]
    [InlineData(148, 3.033470, 3.03347, true)]
    [InlineData(148, 3.033470, 3, false)]
    [InlineData(149, 2.995346, 3, true)]
    public void FindingsUseUnroundedValues(byte grey, double reported, double threshold, bool fails)
    {
        var mark = new RgbaImage(1, 1, new byte[] { grey, grey, grey, 255 });
        var result = Measure(mark, [mark], threshold);
        Assert.Equal(reported, Assert.Single(result.Grounds).Ratio);
        Assert.Equal(fails, result.Findings.Any());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PairRequiresSharedEdgeAndOptInForEnforcement(bool corner)
    {
        static RgbaImage Square(int index)
        {
            var bytes = new byte[16];
            bytes[index * 4 + 3] = 255;
            return new(2, 2, bytes);
        }
        var one = Square(0);
        var two = Square(corner ? 3 : 1);
        var artwork = new RgbaImage(2, 2, one.Pixels.ToArray().Zip(two.Pixels.ToArray(), (a, b) => (byte)(a | b)).ToArray());
        var result = Measure(artwork, [one, two]);
        Assert.Equal(!corner, result.Pairs.Any());
        Assert.Empty(result.Findings);
        Assert.Equal(!corner, Measure(artwork, [one, two], pair: 2).Findings.Any());
    }

    [Theory]
    [InlineData(127, 0)]
    [InlineData(128, 12)]
    [InlineData(255, 12)]
    public void SafeZoneCountsOnlyStrictlyOutsideCircle(byte alpha, int outside)
    {
        var data = new byte[100];
        for (var i = 3; i < data.Length; i += 4) data[i] = alpha;
        var square = new RgbaImage(5, 5, data);
        var result = Measure(square, [square], 1, safe: true);
        Assert.Equal(outside, result.OutsideSafeZone);
        Assert.Equal(outside != 0, result.Findings.Any(f => f.Code == "ASSET_SAFE_ZONE"));
    }

    [Fact]
    public void PixelLimitsIncludeEverySurfaceAndRepeat()
    {
        static AnalysisPlan[] Plan(int regions, params int[] sizes) =>
            AnalysisPlan.Create(1024, 1024, new(new Guid[regions], [], regions + 1),
                LegibilitySettings.Validate(new(sizes, ReferenceSize: 1024)));
        var exact = Plan(7, 1024, 1023, 1022, 1021, 1020, 989, 957, 940);
        Assert.Equal(64_000_000, exact.Sum(p => p.Raster.Pixels) * 8);
        Assert.Equal(64_000_001, new[] { 1024, 1020, 1002, 969, 944 }.Sum(s => s * s) * 13);
        Assert.Equal(EngineErrors.ResourceLimit,
            Assert.Throws<DocumentEngineException>(() => Plan(12, 1024, 1020, 1002, 969, 944)).Code);
        Assert.Throws<DocumentEngineException>(() => Plan(32, 1024, 1024));
    }

    [Fact]
    public void IndependentHardGuardsAcceptTheLastUnitOnly()
    {
        var work = new AnalysisWork();
        var line = new string('A', 63936);
        for (var i = 0; i < 999; i++) work.ChargeText(line);
        Assert.Throws<DocumentEngineException>(() => work.ChargeText(line + "A"));
        work.ChargeText(line);
        Assert.Equal(64_000_000, work.TextUnits);
        work.ChargeImage(8000, 8000);
        Assert.Throws<DocumentEngineException>(() => work.ChargeImage(1, 1));
        Assert.Equal(64_000_000, work.SourcePixels);
        Assert.Throws<ArgumentOutOfRangeException>(() => new AnalysisWork(4294967297));
        Assert.True(work.Reserve(4294967296));
        Assert.False(work.Reserve(1));
    }
}
