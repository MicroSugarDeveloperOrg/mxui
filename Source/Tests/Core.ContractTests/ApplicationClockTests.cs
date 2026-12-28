using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class ApplicationClockTests
{
    [TestMethod]
    public void VirtualTimeStartsHoldingWithoutWaiting()
    {
        long now = Stopwatch.Frequency;
        using var clock = new MxuiApplication.ClockScope(() => now);
        using var scene = new DrawingScene(null);
        var target = new DrawingButton { Content = "Hold", Width = 100, Height = 100 };
        scene.Children.Add(target);
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);
        scene.Arrange(new Rect(0, 0, 200, 200));
        target.Arrange(new Rect(0, 0, 100, 100));
        var states = new List<HoldingState>();
        target.Holding += (_, args) => states.Add(args.HoldingState);
        scene.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Touch)
            { PointerId = 5, X = 10, Y = 10, Button = MouseButton.Left });
        now += Stopwatch.Frequency / 2;
        scene.AdvanceHold();
        Assert.AreEqual(0, states.Count);
        now += Stopwatch.Frequency / 5;
        scene.AdvanceHold();
        CollectionAssert.AreEqual(new[] { HoldingState.Started }, states);
    }

    [TestMethod]
    public void TooltipUsesTheMountedClockAndRestoresNestedScopes()
    {
        long now = Stopwatch.Frequency;
        using var clock = new MxuiApplication.ClockScope(() => now);
        using var scene = new DrawingScene(null);
        AntDesignStyles.Attach(scene);
        var target = new DrawingButton { Content = "A" };
        scene.Children.Add(target);
        scene.OnLoaded();
        scene.Measure(400, 300);
        scene.Arrange(new Rect(0, 0, 400, 300));
        scene.UpdateLayout();
        target.Arrange(new Rect(20, 20, 100, 32));
        DrawingToolTip.SetTip(target, "Tip");
        DrawingToolTip.SetShowDelay(target, 1000);
        using var service = new DrawingToolTipService(scene);
        service.Track(target);
        using (new MxuiApplication.ClockScope(() => 7)) Assert.AreEqual(7L, MxuiApplication.Timestamp());
        service.Advance();
        Assert.IsFalse(target.LogicalChildren.OfType<DrawingToolTip>().Any(t => t.IsOpen));
        now += Stopwatch.Frequency;
        service.Advance();
        Assert.IsTrue(target.LogicalChildren.OfType<DrawingToolTip>().Any(t => t.IsOpen));
    }
}
