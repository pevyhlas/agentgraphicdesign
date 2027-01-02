using System.Text;
using PV.AgentGraphicDesign.Core.Rendering;
using Xunit;

namespace PV.AgentGraphicDesign.Core.Tests.Rendering;

public sealed class MatrixSheetTests
{
    private static readonly SheetCondition Native = new(SheetSize.Native);
    private static readonly SheetReference Unit = new(1, 1, "unit");
    private static readonly MatrixSheetOptions Plain = new(Gap: 0);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReferenceOrderSurvivesTransposeAndOddSparePixels(bool transpose)
    {
        var plan = MatrixSheet.Plan([new(10, 3, "a"), new(3, 10, "a")],
            [Native, new(SheetSize.Edge, 5, "#aBc", 3)], new(Gap: 2, Transpose: transpose));
        Assert.Equal("#aabbcc", plan.Conditions[1].Background);
        Assert.Equal(transpose ? (27, 31) : (31, 27), (plan.Width, plan.Height));
        MatrixCell[] expected = transpose
            ? [
                new(0, 0, 0, 0, new(2, 2, 15, 10), new(4, 5, 10, 3), 10, 3, 1, 1),
                new(0, 1, 1, 0, new(2, 14, 15, 15), new(2, 18, 15, 6), 5, 2, .5, 3),
                new(1, 0, 0, 1, new(19, 2, 6, 10), new(20, 2, 3, 10), 3, 10, 1, 1),
                new(1, 1, 1, 1, new(19, 14, 6, 15), new(19, 14, 6, 15), 2, 5, .5, 3)
            ]
            : [
                new(0, 0, 0, 0, new(2, 2, 10, 6), new(2, 3, 10, 3), 10, 3, 1, 1),
                new(0, 1, 0, 1, new(14, 2, 15, 6), new(14, 2, 15, 6), 5, 2, .5, 3),
                new(1, 0, 1, 0, new(2, 10, 10, 15), new(5, 12, 3, 10), 3, 10, 1, 1),
                new(1, 1, 1, 1, new(14, 10, 15, 15), new(18, 10, 6, 15), 2, 5, .5, 3)
            ];
        Assert.Equal(expected, plan.Cells.ToArray());
    }

    [Fact]
    public void LimitsCountRepeatsAndIncludeBandsAndOutsideGaps()
    {
        static MatrixSheet Grid(int rows, int columns) => MatrixSheet.Plan(
            Enumerable.Repeat(Unit, rows).ToArray(), Enumerable.Repeat(Native, columns).ToArray(), Plain);
        Assert.Equal(256, Grid(64, 4).Cells.Length);
        Assert.Equal(256, Grid(8, 32).Cells.Length);
        Refuse(EngineErrors.InvalidArguments, () => Grid(0, 1));
        Refuse(EngineErrors.InvalidArguments, () => Grid(1, 0));
        Refuse(EngineErrors.ResourceLimit, () => Grid(65, 1));
        Refuse(EngineErrors.ResourceLimit, () => Grid(1, 33));
        Refuse(EngineErrors.ResourceLimit, () => Grid(9, 29));
        Refuse(EngineErrors.ResourceLimit, () => MatrixSheet.CheckCells(257));

        static MatrixSheet Labelled(int h) => MatrixSheet.Plan([new(1, h, "a")], [Native], new(Gap: 1, Labels: true));
        Assert.Equal((130, 8192), (Labelled(8170).Width, Labelled(8170).Height));
        Refuse(EngineErrors.InvalidDimensions, () => Labelled(8171));
        static MatrixSheet Area(int w) => MatrixSheet.Plan([new(w, 8000, "a")], [Native, Native], Plain);
        Assert.Equal(8000, Area(4000).Width);
        Refuse(EngineErrors.ResourceLimit, () => Area(4001));
        MatrixSheet.CheckArea(64_000_000);
        Refuse(EngineErrors.ResourceLimit, () => MatrixSheet.CheckArea(64_000_001));
        Assert.Equal(8192, MatrixSheet.Plan([new(512, 1, "a")], [Native with { Zoom = 16 }], Plain).Width);
        Refuse(EngineErrors.InvalidDimensions, () =>
            MatrixSheet.Plan([new(513, 1, "a")], [Native with { Zoom = 16 }], Plain));
    }

    [Fact]
    public void ViewportAndConditionBoundariesUseRendererRounding()
    {
        static MatrixCell Cell(double w, double h, int edge) =>
            MatrixSheet.Plan([new(w, h, "a")], [new(SheetSize.Edge, edge)], Plain).Cells.Single();
        Assert.Equal(1, Cell(2, 1, 1).RenderHeight);
        Assert.Equal(1000, Cell(1, 1, 1000).Scale);
        Assert.Equal(4096, Cell(5, 2, 4096).RenderWidth);
        Refuse(EngineErrors.InvalidDimensions, () => Cell(1, 1, 1001));
        Refuse(EngineErrors.InvalidDimensions, () => Cell(2.01, 1, 1));
        Refuse(EngineErrors.InvalidDimensions, () => Cell(double.NaN, 1, 1));
        Refuse(EngineErrors.InvalidDimensions, () => Cell(1, 0, 1));
        Refuse(EngineErrors.InvalidProperty, () => Cell(5, 2, 4097));
        Refuse(EngineErrors.InvalidProperty, () => Cell(5, 2, 0));
        Assert.Equal(6144, MatrixSheet.Plan([new(5, 2, "a")], [new(SheetSize.Fit)], new(4096, 1024)).Width);
        foreach (var bad in new MatrixSheetOptions[] { new(7), new(4097), new(Gap: -1), new(Gap: 1025), new(Background: "#0008") })
            Refuse(EngineErrors.InvalidProperty, () => MatrixSheet.Plan([Unit], [Native], bad));
        foreach (var bad in new SheetCondition[] { new(SheetSize.Fit, 42), new(SheetSize.Edge), new((SheetSize)99),
            Native with { Zoom = 0 }, Native with { Zoom = 17 }, Native with { Background = "#abcdef80" } })
            Refuse(EngineErrors.InvalidProperty, () => MatrixSheet.Plan([Unit], [Native, bad], Plain));
    }

    [Fact]
    public void LabelsAreSanitizedAndBoundedByScalarEvenWhenHidden()
    {
        var limit = string.Concat(Enumerable.Repeat("🟠", 256));
        var over = limit + "a";
        var sources = new SheetReference[] { new(1, 1, over), new(1, 1, "a", " \tB\u061cC\u202eD\u2069E\ud800 ") };
        var plan = MatrixSheet.Plan(sources, [Native with { Label = limit }, Native with { Label = "\u200eA\nB" }], Plain);
        Assert.Equal(limit, plan.References[0].Label);
        Assert.Equal(256, plan.References[0].Name.EnumerateRunes().Count());
        Assert.Equal(limit, plan.Conditions[0].Label);
        Assert.Equal("B C D E�", plan.References[1].Label);
        Assert.Equal("A B", plan.Conditions[1].Label);
        Assert.Equal(over, sources[0].Name);
        Refuse(EngineErrors.InvalidProperty, () => MatrixSheet.Plan([Unit with { Label = over }], [Native], Plain));
        Refuse(EngineErrors.InvalidProperty, () => MatrixSheet.Plan([Unit], [Native with { Label = over }], Plain));
    }

    private static void Refuse(string code, Action action) =>
        Assert.Equal(code, Assert.Throws<DocumentEngineException>(action).Code);
}
