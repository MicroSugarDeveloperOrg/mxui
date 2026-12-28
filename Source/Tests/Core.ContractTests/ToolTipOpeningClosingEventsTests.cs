using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class ToolTipOpeningClosingEventsTests
{
    private static (DrawingScene Scene, DrawingButton Target) Mount()
    {
        var scene = new DrawingScene(null); AntDesignStyles.Attach(scene);
        var target = new DrawingButton { Content = "Target" }; scene.Children.Add(target);
        scene.OnLoaded(); scene.Measure(400, 300); scene.Arrange(new Rect(0, 0, 400, 300)); scene.UpdateLayout();
        target.Arrange(new Rect(20, 20, 100, 32));
        DrawingToolTip.SetTip(target, "Tip"); DrawingToolTip.SetShowDelay(target, 0);
        return (scene, target);
    }

    [TestMethod]
    public void OpeningAndClosingAreRaisedOnTheTargetAroundTheTooltip()
    {
        var (scene, target) = Mount(); using var _ = scene;
        var log = new List<string>();
        using var opening = DrawingToolTip.AddToolTipOpeningHandler(target, (_, e) => log.Add("opening:" + ReferenceEquals(e.Source, target)));
        using var closing = DrawingToolTip.AddToolTipClosingHandler(target, (_, _) => log.Add("closing"));
        using var service = new DrawingToolTipService(scene);
        service.Track(target); service.Advance(); service.Advance();
        var tip = target.LogicalChildren.OfType<DrawingToolTip>().Single(); Assert.IsTrue(tip.IsOpen);
        service.Hide();
        CollectionAssert.AreEqual(new[] { "opening:True", "closing" }, log, "Opening is raised once per opening, closing before the tooltip closes.");
    }

    [TestMethod]
    public void CancellingOpeningKeepsTheTooltipClosedWithoutAskingEveryFrame()
    {
        var (scene, target) = Mount(); using var _ = scene;
        var asked = 0;
        using var opening = DrawingToolTip.AddToolTipOpeningHandler(target, (_, e) => { asked++; e.Cancel = true; });
        using var service = new DrawingToolTipService(scene);
        service.Track(target); service.Advance(); service.Advance(); service.Advance();
        Assert.IsFalse(target.LogicalChildren.OfType<DrawingToolTip>().Any(tip => tip.IsOpen));
        Assert.AreEqual(1, asked, "A declined tooltip is not requested again while the target stays the same.");
        service.Track(null); service.Hide(); service.Track(target); service.Advance();
        Assert.AreEqual(2, asked, "A new hover asks again.");
    }
}
