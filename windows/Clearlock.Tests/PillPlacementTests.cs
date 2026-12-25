using Clearlock.Core;

namespace Clearlock.Tests;

[TestClass]
public class PillPlacementTests
{
    // A second display left of the main one, with a taskbar at the bottom.
    private static readonly PixelRect Screen = new(-2560, 200, 2560, 1440);
    private static readonly PixelRect Work = new(-2560, 200, 2560, 1392);
    private const double TextWidth = 118;

    public static IEnumerable<object[]> All =>
        from position in Enum.GetValues<PillPosition>()
        from size in Enum.GetValues<PillSize>()
        from scale in new[] { 1.0, 1.25, 1.5, 2.0 }
        select new object[] { position, size, scale };

    private static PixelRect Frame(PillPosition position, PillSize size, double scale)
    {
        var m = PillMetrics.For(size, TextWidth);
        return PillPlacement.Frame(position, Screen, Work, m.Width, m.Height, scale);
    }

    [TestMethod]
    [DynamicData(nameof(All))]
    public void The_whole_pill_is_on_screen_clear_of_the_edges_and_taskbar(PillPosition position, PillSize size, double scale)
    {
        var pill = Frame(position, size, scale);
        var margin = (int)Math.Round(PillPlacement.EdgeMargin * scale);
        Assert.IsTrue(pill.Left >= Work.Left + margin && pill.Right <= Work.Right - margin);
        Assert.IsTrue(pill.Top >= Work.Top + margin && pill.Bottom <= Work.Bottom - margin);
    }

    [TestMethod]
    [DynamicData(nameof(All))]
    public void Each_position_is_on_its_own_side(PillPosition position, PillSize size, double scale)
    {
        var pill = Frame(position, size, scale);
        var x = pill.Left + pill.Width / 2 - (Screen.Left + Screen.Width / 2);
        var y = pill.Top + pill.Height / 2 - (Screen.Top + Screen.Height / 2);
        Assert.AreEqual((int)position % 3 - 1, Math.Abs(x) <= 1 ? 0 : Math.Sign(x));
        if ((int)position / 3 == 1) Assert.IsTrue(y < 0 && y > -Screen.Height / 10);
        else Assert.AreEqual((int)position / 3 - 1, Math.Sign(y));
    }

    [TestMethod]
    public void Grid_cells_match_the_screen()
    {
        Assert.AreEqual(PillPosition.TopLeft, PillPlacement.At(0, 0));
        Assert.AreEqual(PillPosition.Center, PillPlacement.At(1, 1));
        Assert.AreEqual(PillPosition.BottomRight, PillPlacement.At(2, 2));
        Assert.IsNull(PillPlacement.At(3, 0));
        Assert.IsNull(PillPlacement.At(0, -1));
    }

    [TestMethod]
    public void Sizes_match_the_Mac()
    {
        var regular = PillMetrics.For(PillSize.Regular, TextWidth);
        var small = PillMetrics.For(PillSize.Small, TextWidth);
        var tiny = PillMetrics.For(PillSize.Tiny, TextWidth);
        Assert.AreEqual((330.0, 64.0), (regular.Width, regular.Height));
        Assert.AreEqual((252.0, 46.0), (small.Width, small.Height));
        Assert.AreEqual(36.0, tiny.Height);
        Assert.AreEqual(TextWidth, tiny.TextWidth);
        Assert.AreEqual(TextWidth, tiny.FieldWidth + 6 + tiny.SubmitSymbol);
    }
}
