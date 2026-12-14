using Ledge.Core;
using Xunit;

namespace Ledge.Tests;

public class PlacementTests
{
    // 1920×1080, панель задач снизу 48 px, масштаб 100 %
    private static readonly ScreenInfo Screen = new(
        new RectD(0, 0, 1920, 1080), new RectD(0, 0, 1920, 1032), 1.0);

    // 2560×1440 справа от основного, масштаб 150 %
    private static readonly ScreenInfo Hi = new(
        new RectD(1920, 0, 2560, 1440), new RectD(1920, 0, 2560, 1392), 1.5);

    [Fact]
    public void DefaultIsLeftMiddle()
    {
        var p = new Placement(null);
        var card = p.CardRect(Screen, 3);
        Assert.Equal(M.EdgeGap, card.Left);
        Assert.Equal(M.CardW, card.W);
        Assert.Equal(Screen.Work.CenterY, card.CenterY, 0);
        Assert.True(p.IsAtHome(Screen));
    }

    [Fact]
    public void WindowHasGutter()
    {
        var p = new Placement(null);
        var card = p.CardRect(Screen, 2);
        var win = p.WindowFrame(Screen, 2);
        Assert.Equal(card.Left - M.Gutter, win.Left);
        Assert.Equal(card.W + M.Gutter * 2, win.W);
    }

    [Fact]
    public void SnapsToNearestEdge()
    {
        var p = new Placement(null);
        // центр карточки у правого края
        var frame = p.Snap(Screen, new PointD(1700, 400), 1);
        Assert.Equal(ShelfEdge.Right, p.Edge);
        Assert.Equal(1920 - M.EdgeGap, p.CardRect(Screen, 1).Right);
        Assert.False(p.IsAtHome(Screen));

        p.Snap(Screen, new PointD(800, 960), 1);
        Assert.Equal(ShelfEdge.Bottom, p.Edge);
        Assert.Equal(1032 - M.EdgeGap, p.CardRect(Screen, 1).Bottom);

        p.Snap(Screen, new PointD(800, -40), 1);
        Assert.Equal(ShelfEdge.Top, p.Edge);
        Assert.Equal(M.EdgeGap, p.CardRect(Screen, 1).Top);
        Assert.True(frame.W > 0);
    }

    [Fact]
    public void SnapRemembersPositionAlongEdge()
    {
        var p = new Placement(null);
        p.Snap(Screen, new PointD(-30, 100), 0);
        Assert.Equal(ShelfEdge.Left, p.Edge);
        var card = p.CardRect(Screen, 0);
        var expectedCenter = 100 + M.Gutter + M.CardHeight(0) / 2;
        Assert.Equal(expectedCenter, card.CenterY, 0);
        Assert.False(p.IsAtHome(Screen));
    }

    [Fact]
    public void CardStaysOnScreenWhenTall()
    {
        var p = new Placement(null);
        p.Snap(Screen, new PointD(-30, 1000), 7);
        var card = p.CardRect(Screen, 7);
        Assert.True(card.Bottom <= Screen.Work.Bottom);
        Assert.True(card.Top >= Screen.Work.Top);
    }

    [Fact]
    public void HotZoneOnlyAtEdgeNearCard()
    {
        var p = new Placement(null);
        var card = p.CardRect(Screen, 2);
        Assert.True(p.HotContains(Screen, new PointD(0, card.CenterY), 2));
        Assert.True(p.HotContains(Screen, new PointD(3, card.Top - 30), 2));
        Assert.False(p.HotContains(Screen, new PointD(20, card.CenterY), 2));
        Assert.False(p.HotContains(Screen, new PointD(0, 5), 2));
    }

    [Fact]
    public void RightHotZoneReachableByCursor()
    {
        var p = new Placement(null);
        p.Snap(Screen, new PointD(1800, 400), 1);
        var card = p.CardRect(Screen, 1);
        // самый правый пиксель, до которого доходит курсор, — 1919
        Assert.True(p.HotContains(Screen, new PointD(1919, card.CenterY), 1));
    }

    [Fact]
    public void BottomHotZoneIncludesTaskbar()
    {
        var p = new Placement(null);
        p.Snap(Screen, new PointD(800, 960), 1);
        var card = p.CardRect(Screen, 1);
        Assert.True(p.HotContains(Screen, new PointD(card.CenterX, 1079), 1));
        Assert.False(p.HotContains(Screen, new PointD(card.CenterX, 900), 1));
    }

    [Fact]
    public void LiveRectReachesScreenEdge()
    {
        var p = new Placement(null);
        p.Snap(Screen, new PointD(800, 960), 1);
        var live = p.LiveRect(Screen, 1);
        Assert.Equal(1080, live.Bottom);
        Assert.True(live.Contains(new PointD(p.CardRect(Screen, 1).CenterX, 1070)));
    }

    [Fact]
    public void TeaseLeavesOnlyLip()
    {
        var p = new Placement(null);
        p.Snap(Screen, new PointD(1800, 400), 3);
        var card = p.CardRect(Screen, 3);
        var (dx, dy) = p.TeaseOffset(Screen, 3);
        Assert.Equal(0, dy);
        Assert.Equal(1920 - M.TeasePeek, card.Left + dx, 0);
    }

    [Fact]
    public void HomeZoneIsLeftMiddle()
    {
        var p = new Placement(null);
        Assert.True(p.HomeContains(Screen, new PointD(0, 516)));
        Assert.False(p.HomeContains(Screen, new PointD(0, 20)));
        Assert.False(p.HomeContains(Screen, new PointD(200, 516)));
    }

    [Fact]
    public void ScalesWithMonitor()
    {
        var p = new Placement(null);
        var card = p.CardRect(Hi, 1);
        Assert.Equal(Math.Round(M.CardW * 1.5), card.W);
        Assert.Equal(1920 + M.EdgeGap * 1.5, card.Left);
        Assert.True(p.HotContains(Hi, new PointD(1920, card.CenterY), 1));
    }

    [Fact]
    public void WidePanelColumnAndBand()
    {
        var p = new Placement(null);
        var (panel, wDip, hDip) = p.WidePanel(Screen, 5);
        Assert.Equal(W.ColW, wDip);
        Assert.Equal(W.BarTallH + W.Pad * 2 + 3 * W.CardH + 2 * W.Gap, hDip);
        Assert.Equal(M.EdgeGap, panel.Left);

        p.Snap(Screen, new PointD(800, 960), 1);
        (panel, wDip, hDip) = p.WidePanel(Screen, 5);
        Assert.Equal(W.StripH, hDip);
        Assert.Equal(1032 - M.EdgeGap, panel.Bottom);
        Assert.Equal(1920 - M.EdgeGap * 2, panel.W);
    }

    [Fact]
    public void WideColumnNeverTallerThanScreen()
    {
        var p = new Placement(null);
        var (panel, _, _) = p.WidePanel(Screen, 200);
        Assert.True(panel.Top >= Screen.Work.Top);
        Assert.True(panel.Bottom <= Screen.Work.Bottom);
    }

    [Fact]
    public void PlacementSurvivesRestart()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ledge-test-" + Guid.NewGuid());
        var file = Path.Combine(dir, "settings.json");
        var p = new Placement(new Settings(file));
        p.Snap(Screen, new PointD(800, 960), 1);
        var again = new Placement(new Settings(file));
        Assert.Equal(ShelfEdge.Bottom, again.Edge);
        Assert.Equal(p.Along!.Value, again.Along!.Value, 6);
        Directory.Delete(dir, true);
    }
}
