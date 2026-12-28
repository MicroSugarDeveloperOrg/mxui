using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4: attached ToolTip placement settings on the element reach the tooltip it opens.</summary>
[TestClass]
public class P4ToolTipAttachedContractTests
{
    [TestMethod]
    public void ElementPlacementSettingsApplyToItsTooltip()
    {
        using var scene = new DrawingScene(); using var target = new DrawingButton(); scene.Children.Add(target);
        scene.Arrange(new Rect(0, 0, 400, 300)); target.Arrange(new Rect(100, 100, 80, 32)); scene.OnLoaded();
        DrawingToolTip.SetTip(target, "Save"); DrawingToolTip.SetShowDelay(target, 0);
        DrawingToolTip.SetTipPlacement(target, ToolTipPlacement.BottomLeft);
        DrawingToolTip.SetTipHorizontalOffset(target, -2); DrawingToolTip.SetTipVerticalOffset(target, 6);
        using var service = new DrawingToolTipService(scene); service.Track(target); service.Advance();
        var tip = target.LogicalChildren.OfType<DrawingToolTip>().Single();
        Assert.IsTrue(tip.IsOpen);
        Assert.AreEqual(ToolTipPlacement.BottomLeft, tip.TipPlacement);
        Assert.AreEqual(-2, tip.HorizontalOffset); Assert.AreEqual(6, tip.VerticalOffset);
    }

    [TestMethod]
    public void AnExplicitTooltipsOwnPlacementWins()
    {
        using var scene = new DrawingScene(); using var target = new DrawingButton(); scene.Children.Add(target);
        scene.Arrange(new Rect(0, 0, 400, 300)); target.Arrange(new Rect(100, 100, 80, 32)); scene.OnLoaded();
        using var explicitTip = new DrawingToolTip { Content = "Explicit", TipPlacement = ToolTipPlacement.Right };
        DrawingToolTip.SetTip(target, explicitTip); DrawingToolTip.SetShowDelay(target, 0);
        DrawingToolTip.SetTipPlacement(target, ToolTipPlacement.Bottom);
        using var service = new DrawingToolTipService(scene); service.Track(target); service.Advance();
        Assert.IsTrue(explicitTip.IsOpen);
        Assert.AreEqual(ToolTipPlacement.Right, explicitTip.TipPlacement);
    }
}
