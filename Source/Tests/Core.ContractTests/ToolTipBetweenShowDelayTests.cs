using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class ToolTipBetweenShowDelayTests
{
    private static (DrawingScene Scene, DrawingButton A, DrawingButton B) Mount(int betweenOnB)
    {
        var scene = new DrawingScene(null); AntDesignStyles.Attach(scene);
        var a = new DrawingButton { Content = "A" }; var b = new DrawingButton { Content = "B" };
        scene.Children.Add(a); scene.Children.Add(b);
        scene.OnLoaded(); scene.Measure(400, 300); scene.Arrange(new Rect(0, 0, 400, 300)); scene.UpdateLayout();
        a.Arrange(new Rect(20, 20, 100, 32)); b.Arrange(new Rect(140, 20, 100, 32));
        foreach (var target in new[] { a, b }) { DrawingToolTip.SetTip(target, "Tip " + target.Content); DrawingToolTip.SetShowDelay(target, 1000); }
        DrawingToolTip.SetBetweenShowDelay(b, betweenOnB);
        return (scene, a, b);
    }
    private static bool Open(DrawingButton target) => target.LogicalChildren.OfType<DrawingToolTip>().Any(tip => tip.IsOpen);

    [TestMethod]
    public void MovingFromAnOpenTooltipShowsTheNextOneWithoutItsShowDelay()
    {
        var (scene, a, b) = Mount(betweenOnB: 100); using var _ = scene;
        using var service = new DrawingToolTipService(scene);
        service.Track(a); service.Advance(TimeSpan.FromMilliseconds(500)); Assert.IsFalse(Open(a), "Fixture: ShowDelay applies to the first tooltip.");
        service.Advance(TimeSpan.FromMilliseconds(600)); Assert.IsTrue(Open(a));
        service.Track(b); service.Advance(TimeSpan.Zero);
        Assert.IsTrue(Open(b), "Within BetweenShowDelay the next tooltip opens at once.");
    }

    [TestMethod]
    public void ZeroBetweenShowDelayAlwaysWaits()
    {
        var (scene, a, b) = Mount(betweenOnB: 0); using var _ = scene;
        using var service = new DrawingToolTipService(scene);
        service.Track(a); service.Advance(TimeSpan.FromMilliseconds(1100)); Assert.IsTrue(Open(a));
        service.Track(b); service.Advance(TimeSpan.Zero);
        Assert.IsFalse(Open(b), "0 disables the quick switch.");
    }
}
