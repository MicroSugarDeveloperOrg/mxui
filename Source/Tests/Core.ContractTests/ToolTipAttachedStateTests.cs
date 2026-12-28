using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard ToolTip.IsOpen (two-way), ShouldUseOverlayLayer and CustomPopupPlacementCallback attached to the
/// target (DrawingToolTip.TipIsOpen / TipShouldUseOverlayLayer / TipCustomPopupPlacementCallback).</summary>
[TestClass]
public sealed class ToolTipAttachedStateTests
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
    private static DrawingToolTip? Tip(DrawingButton target) => target.LogicalChildren.OfType<DrawingToolTip>().SingleOrDefault();

    [TestMethod]
    public void SettingIsOpenShowsAndHidesTheTooltip()
    {
        var (scene, target) = Mount(); using var _ = scene;
        DrawingToolTip.SetTipIsOpen(target, true);
        Assert.IsTrue(Tip(target)?.IsOpen == true, "IsOpen=true opens the target's tooltip without hovering.");
        Assert.IsTrue(DrawingToolTip.GetTipIsOpen(target));
        DrawingToolTip.SetTipIsOpen(target, false);
        Assert.IsFalse(Tip(target)!.IsOpen, "IsOpen=false closes it.");
    }

    [TestMethod]
    public void HoverOpeningAndClosingAreWrittenBackToIsOpen()
    {
        var (scene, target) = Mount(); using var _ = scene;
        using var service = new DrawingToolTipService(scene);
        service.Track(target); service.Advance(); service.Advance();
        Assert.IsTrue(Tip(target)!.IsOpen);
        Assert.IsTrue(DrawingToolTip.GetTipIsOpen(target), "A hover-opened tooltip reports IsOpen=true (bindable two-way).");
        service.Hide();
        Assert.IsFalse(DrawingToolTip.GetTipIsOpen(target), "Closing writes IsOpen back to false.");
    }

    [TestMethod]
    public void OpeningWithoutContentShowsNothingAndLaterContentCanOpen()
    {
        var (scene, target) = Mount(); using var _ = scene;
        DrawingToolTip.SetTip(target, null);
        DrawingToolTip.SetTipIsOpen(target, true);
        Assert.IsFalse(Tip(target)?.IsOpen == true, "Nothing to show opens nothing (IsOpen stays as set, as in the standard).");
        DrawingToolTip.SetTipIsOpen(target, false);
        DrawingToolTip.SetTip(target, "Tip");
        DrawingToolTip.SetTipIsOpen(target, true);
        Assert.IsTrue(Tip(target)!.IsOpen, "Once there is content the same request opens it.");
    }

    [TestMethod]
    public void OverlayLayerAndPlacementCallbackApplyToTheTooltip()
    {
        var (scene, target) = Mount(); using var _ = scene;
        CustomPopupPlacementCallback callback = _ => { };
        DrawingToolTip.SetTipShouldUseOverlayLayer(target, true);
        DrawingToolTip.SetTipCustomPopupPlacementCallback(target, callback);
        DrawingToolTip.SetTipIsOpen(target, true);
        var tip = Tip(target)!;
        Assert.AreEqual(DrawingPopupPresentationMode.Scene, tip.GetValue(DrawingPopup.PresentationModeProperty), "ShouldUseOverlayLayer presents in the scene's overlay layer.");
        Assert.AreSame(callback, tip.CustomPopupPlacementCallback);
        DrawingToolTip.SetTipIsOpen(target, false);
        DrawingToolTip.SetTipShouldUseOverlayLayer(target, false);
        DrawingToolTip.SetTipIsOpen(target, true);
        Assert.AreNotEqual(ValueSource.Template, tip.GetValueSource(DrawingPopup.PresentationModeProperty), "Clearing it withdraws the overlay setting.");
    }
}
