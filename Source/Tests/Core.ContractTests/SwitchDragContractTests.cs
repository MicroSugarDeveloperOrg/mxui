using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class SwitchDragContractTests
{
    private sealed class Host : IDisposable
    {
        public DrawingScene Scene { get; } = new(null);
        private readonly IDisposable _styles;
        public DrawingSwitch Switch { get; } = new();
        public AntDesignSwitchPresenter Presenter => Switch.TemplateNameScope!.Get<AntDesignSwitchPresenter>("PART_Switch");
        public Host()
        {
            _styles = AntDesignStyles.Attach(Scene);
            var stack = new DrawingStack(); stack.Children.Add(Switch); Scene.Content = stack; Scene.OnLoaded();
            Scene.Measure(300, 200); Scene.Arrange(new Rect(0, 0, 300, 200)); Scene.UpdateLayout(); Scene.OnGotFocus(EventArgs.Empty);
        }
        public Rect Bounds => DrawingVisualGeometry.GetBounds(Scene, Switch)!.Value;
        public void Press(double x) => Scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = Bounds.X + x, Y = Bounds.Y + Bounds.Height / 2, PointerId = 1, Button = MouseButton.Left });
        public void Move(double x) => Scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = Bounds.X + x, Y = Bounds.Y + Bounds.Height / 2, PointerId = 1, Button = MouseButton.Left });
        public void Release(double x) => Scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Mouse) { X = Bounds.X + x, Y = Bounds.Y + Bounds.Height / 2, PointerId = 1, Button = MouseButton.Left });
        public void Dispose() { Switch.Dispose(); _styles.Dispose(); Scene.Dispose(); }
    }

    [TestMethod]
    public void DraggingTheKnobPastHalfwayCommitsThatSide()
    {
        using var host = new Host(); var toggle = host.Switch;
        var width = host.Bounds.Width; Assert.IsTrue(width > 20);
        host.Press(4); host.Move(6);
        Assert.IsFalse(toggle.IsDragging, "Movement under the threshold is still a click.");
        host.Move(width * .45);
        Assert.IsTrue(toggle.IsDragging); CollectionAssert.Contains(toggle.StyleStates.ToArray(), "dragging");
        Assert.IsTrue(toggle.KnobDragPosition is > 0 and < 1);
        Assert.AreEqual(toggle.KnobDragPosition, host.Presenter.DragPosition, "The theme presenter follows the drag.");
        Assert.AreEqual(toggle.KnobDragPosition, host.Presenter.ThumbPosition, 1e-9);
        host.Move(width - 2); Assert.AreEqual(1d, toggle.KnobDragPosition, "The knob stops at the on side.");
        host.Release(width - 2);
        Assert.IsTrue(toggle.IsChecked == true); Assert.IsFalse(toggle.IsDragging);
        Assert.IsTrue(double.IsNaN(host.Presenter.DragPosition));
        CollectionAssert.DoesNotContain(toggle.StyleStates.ToArray(), "dragging");
    }

    [TestMethod]
    public void DragReleasedNearItsStartKeepsTheValueAndClicksStillToggle()
    {
        using var host = new Host(); var toggle = host.Switch; var width = host.Bounds.Width;
        host.Press(4); host.Move(4 + width * .2); Assert.IsTrue(toggle.IsDragging);
        host.Release(4 + width * .2);
        Assert.IsTrue(toggle.IsChecked == false, "Dropped before halfway: stays off, no extra toggle from the click.");
        host.Press(4); host.Release(4);
        Assert.IsTrue(toggle.IsChecked == true, "A plain click toggles.");
        toggle.IsEnabled = false;
        host.Press(4); host.Move(width - 2);
        Assert.IsFalse(toggle.IsDragging, "A disabled switch does not drag.");
    }
}
