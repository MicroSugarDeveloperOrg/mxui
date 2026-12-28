using MicroSugar.Mxui.Animations;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class InteractionMotionTests
{
    [TestMethod]
    public void InertiaHasTheSameTerminalPositionAcrossDisplayIntervalsAndNeverLeavesPreparedBounds()
    {
        var whole = Drag(10, 1000, 200); var divided = Drag(10, 1000, 200);
        whole.Advance(TimeSpan.FromSeconds(2));
        for (var i = 0; i < 240; i++) divided.Advance(TimeSpan.FromSeconds(2d / 240));
        Assert.AreEqual(whole.Position, divided.Position, 1e-5); Assert.IsFalse(whole.IsActive); Assert.IsFalse(divided.IsActive);
        var bounded = Drag(10, 25, 200); bounded.Advance(TimeSpan.FromSeconds(1));
        Assert.AreEqual(25, bounded.Position); Assert.AreEqual(0, bounded.Velocity);
    }
    private static InteractionMotion Drag(double position, double maximum, double velocity, double snap = 0)
    {
        var motion = new InteractionMotion(position, 0, maximum, snapInterval: snap);
        motion.BeginDrag(); motion.DragTo(position, velocity); motion.Release(); return motion;
    }
    [TestMethod]
    public void SnapUsesProjectedDestinationAndRetargetPreservesVelocityWhileNewDragTakesOwnership()
    {
        var motion = Drag(45, 1000, 400, 50); motion.Advance(TimeSpan.FromMilliseconds(30));
        var position = motion.Position; var velocity = motion.Velocity;
        motion.SpringTo(10); Assert.AreEqual(position, motion.Position); Assert.AreEqual(velocity, motion.Velocity);
        motion.Advance(TimeSpan.FromSeconds(10)); Assert.AreEqual(10, motion.Position); Assert.IsFalse(motion.IsActive);
        motion.BeginDrag(); motion.DragTo(63, 0); motion.Release(); motion.Advance(TimeSpan.FromSeconds(10));
        Assert.AreEqual(50, motion.Position);
        motion.BeginDrag(); motion.DragTo(75, -100); Assert.AreEqual(75, motion.Position); Assert.IsFalse(motion.IsActive);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => motion.DragTo(double.NaN, 0));
        Assert.AreEqual(75, motion.Position); motion.Stop(); Assert.AreEqual(InteractionMotionPhase.Idle, motion.Phase);
    }
    [TestMethod]
    public void RealScrollViewerSnapsAfterSlowTouchReleaseAndExplicitScrollCancels()
    {
        using var scene = new DrawingScene(); using var content = new DrawingPanel { Height = 1000 };
        using var viewer = new DrawingScrollViewer { Content = content, SnapInterval = new Point(0, 50) };
        scene.Children.Add(viewer); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        viewer.Measure(200, 100); viewer.Arrange(new(0, 0, 200, 100));
        void Touch(PointerPhase phase, double y, double stamp) => DrawingInputRoutedEvents.RaisePointer(content,
            phase == PointerPhase.Pressed ? DrawingInputRoutedEvents.PointerPressed : phase == PointerPhase.Moved ? DrawingInputRoutedEvents.PointerMoved : DrawingInputRoutedEvents.PointerReleased,
            new PointerEventArgs(phase, PointerDeviceType.Touch) { PointerId = 1, Button = MouseButton.Left, X = 50, Y = y, Timestamp = stamp });
        Touch(PointerPhase.Pressed, 80, 100); Touch(PointerPhase.Moved, 17, 120); Touch(PointerPhase.Released, 17, 500);
        Assert.IsTrue(viewer.IsInertiaActive); viewer.AdvanceInertia(TimeSpan.FromSeconds(5));
        Assert.AreEqual(50, viewer.VerticalOffset); Assert.IsFalse(viewer.IsInertiaActive);
        viewer.ScrollTo(17); Assert.AreEqual(17, viewer.VerticalOffset); Assert.IsFalse(viewer.IsInertiaActive);
        viewer.SnapInterval = new Point(double.NaN, 0);
        Assert.AreEqual(new Point(0, 50), viewer.SnapInterval, "Invalid style/local values must not replace a valid spacing.");
    }
}
