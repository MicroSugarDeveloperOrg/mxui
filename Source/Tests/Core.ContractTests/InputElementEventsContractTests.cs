using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class InputElementEventsContractTests
{
    private static PointerEventArgs Touch(PointerPhase phase, double x, double y, PointerDeviceType device = PointerDeviceType.Touch)
        => new(phase, device) { PointerId = 5, X = x, Y = y, Button = MouseButton.Left };

    private static (DrawingScene Scene, DrawingButton Target) Mount()
    {
        var scene = new DrawingScene(null);
        var target = new DrawingButton { Content = "Hold", Width = 100, Height = 100 };
        scene.Children.Add(target);
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        scene.Arrange(new Rect(0, 0, 200, 200)); target.Arrange(new Rect(0, 0, 100, 100));
        return (scene, target);
    }

    [TestMethod]
    public void CaptureLossFollowsReleaseCancellationAndTransfer()
    {
        var (scene, target) = Mount();
        using var _ = scene; var lost = 0; target.PointerCaptureLost += (_, _) => lost++;
        scene.OnPointerPressed(Touch(PointerPhase.Pressed, 10, 10));
        Assert.AreSame(target, scene.GetCapturedElement(5));
        scene.OnPointerReleased(Touch(PointerPhase.Released, 10, 10));
        Assert.AreEqual(1, lost, "Releasing the pointer ends capture.");
        scene.OnPointerPressed(Touch(PointerPhase.Pressed, 10, 10));
        scene.OnPointerCancelled(Touch(PointerPhase.Cancelled, 10, 10));
        Assert.AreEqual(2, lost, "Cancellation ends capture.");
        scene.OnPointerPressed(Touch(PointerPhase.Pressed, 10, 10));
        Assert.IsTrue(scene.TryTransferPointerCapture(5, target, scene));
        Assert.AreEqual(3, lost, "Transferring capture to an ancestor takes it from the element.");
        scene.OnPointerCancelled(Touch(PointerPhase.Cancelled, 10, 10));
    }

    [TestMethod]
    public void HoldingStartsAfterTheDelayAndCompletesOrCancels()
    {
        var (scene, target) = Mount();
        using var _ = scene; var states = new List<HoldingState>();
        target.Holding += (_, args) => states.Add(args.HoldingState);
        scene.OnPointerPressed(Touch(PointerPhase.Pressed, 10, 10));
        scene.AdvanceHold(); Assert.AreEqual(0, states.Count, "Nothing before the hold delay.");
        Thread.Sleep(650); scene.AdvanceHold();
        CollectionAssert.AreEqual(new[] { HoldingState.Started }, states);
        scene.OnPointerReleased(Touch(PointerPhase.Released, 10, 10));
        CollectionAssert.AreEqual(new[] { HoldingState.Started, HoldingState.Completed }, states);

        states.Clear();
        scene.OnPointerPressed(Touch(PointerPhase.Pressed, 10, 10));
        Thread.Sleep(650); scene.AdvanceHold();
        scene.OnPointerMoved(Touch(PointerPhase.Moved, 40, 10));
        CollectionAssert.AreEqual(new[] { HoldingState.Started, HoldingState.Canceled }, states, "Moving past the slop cancels.");
        scene.OnPointerReleased(Touch(PointerPhase.Released, 40, 10));

        states.Clear();
        scene.OnPointerPressed(Touch(PointerPhase.Pressed, 10, 10, PointerDeviceType.Mouse));
        Thread.Sleep(650); scene.AdvanceHold();
        Assert.AreEqual(0, states.Count, "A mouse hold needs IsHoldWithMouseEnabled.");
        scene.OnPointerReleased(Touch(PointerPhase.Released, 10, 10, PointerDeviceType.Mouse));
        target.IsHoldWithMouseEnabled = true;
        scene.OnPointerPressed(Touch(PointerPhase.Pressed, 10, 10, PointerDeviceType.Mouse));
        Thread.Sleep(650); scene.AdvanceHold();
        CollectionAssert.AreEqual(new[] { HoldingState.Started }, states);
        scene.OnPointerReleased(Touch(PointerPhase.Released, 10, 10, PointerDeviceType.Mouse));

        states.Clear(); target.IsHoldingEnabled = false;
        scene.OnPointerPressed(Touch(PointerPhase.Pressed, 10, 10));
        Thread.Sleep(650); scene.AdvanceHold();
        Assert.AreEqual(0, states.Count, "IsHoldingEnabled = false turns holding off.");
        scene.OnPointerReleased(Touch(PointerPhase.Released, 10, 10));
    }

    [TestMethod]
    public void FocusChangesCanBeCancelledFromEitherSide()
    {
        using var scene = new DrawingScene(null);
        var first = new DrawingButton { Content = "A" }; var second = new DrawingButton { Content = "B" };
        var stack = new DrawingStack(); stack.Children.Add(first); stack.Children.Add(second); scene.Children.Add(stack);
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); scene.Arrange(new Rect(0, 0, 200, 200)); stack.Arrange(new Rect(0, 0, 200, 200));
        var log = new List<string>();
        first.LosingFocus += (_, args) => { log.Add("losing " + ((DrawingButton)args.NewFocusedElement!).Content); };
        second.GettingFocus += (_, args) => log.Add("getting from " + ((DrawingButton?)args.OldFocusedElement)?.Content);
        first.Focus(); Assert.IsTrue(first.IsFocused);
        log.Clear();
        second.Focus();
        CollectionAssert.AreEqual(new[] { "losing B", "getting from A" }, log);
        Assert.IsTrue(second.IsFocused);

        first.GettingFocus += (_, args) => args.Cancel = true;
        first.Focus();
        Assert.IsTrue(second.IsFocused, "A cancelled GettingFocus keeps the current focus.");
        stack.LosingFocus += (_, args) => args.Cancel = true;
        first.Focus();
        Assert.IsTrue(second.IsFocused, "LosingFocus bubbles and can be cancelled by an ancestor.");
    }

    [TestMethod]
    public void TextInputBubblesBeforeTheEditorAndCanSuppressIt()
    {
        using var scene = new DrawingScene(null);
        var box = new DrawingTextBox { Width = 120, Height = 30 }; var panel = new DrawingStack(); panel.Children.Add(box); scene.Children.Add(panel);
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); scene.Arrange(new Rect(0, 0, 200, 200)); panel.Arrange(new Rect(0, 0, 200, 200));
        box.Focus();
        var seen = new List<string>();
        panel.TextInput += (_, args) => { seen.Add(args.Text); if (args.Text == "x") args.Handled = true; };
        scene.OnTextInput(new TextInputEventArgs("a"));
        scene.OnTextInput(new TextInputEventArgs("x"));
        CollectionAssert.AreEqual(new[] { "a", "x" }, seen);
        Assert.AreEqual("a", box.Text, "Handled text is not inserted.");
    }

    [TestMethod]
    public void TouchPadGesturesRouteFromTheElementUnderThePointer()
    {
        var (scene, target) = Mount();
        using var _ = scene; var seen = new List<string>();
        target.PointerTouchPadGestureMagnify += (_, args) => seen.Add("magnify " + args.Delta.X);
        target.PointerTouchPadGestureRotate += (_, args) => seen.Add("rotate " + args.Delta.X);
        target.PointerTouchPadGestureSwipe += (_, args) => { seen.Add("swipe " + args.Delta.X + "," + args.Delta.Y); args.Handled = true; };
        scene.OnTouchPadGesture(new TouchPadGestureEventArgs(TouchPadGestureKind.Magnify, .25) { X = 10, Y = 10 });
        scene.OnTouchPadGesture(new TouchPadGestureEventArgs(TouchPadGestureKind.Rotate, 15) { X = 10, Y = 10 });
        var swipe = new TouchPadGestureEventArgs(TouchPadGestureKind.Swipe, -1, 0) { X = 10, Y = 10 };
        scene.OnTouchPadGesture(swipe);
        scene.OnTouchPadGesture(new TouchPadGestureEventArgs(TouchPadGestureKind.Magnify, .5) { X = 150, Y = 150 });
        CollectionAssert.AreEqual(new[] { "magnify 0.25", "rotate 15", "swipe -1,0" }, seen, "Only gestures over the element reach it: " + string.Join(" | ", seen));
        Assert.IsTrue(swipe.Handled);
    }

    [TestMethod]
    public void CaptureChangingCanKeepCaptureAndHoldCancellationRaisesContextCanceled()
    {
        var (scene, target) = Mount();
        using var _ = scene;
        target.PointerCaptureChanging += (_, args) => { Assert.AreSame(scene, args.NewCapture); args.Cancel = true; };
        scene.OnPointerPressed(Touch(PointerPhase.Pressed, 10, 10));
        Assert.IsFalse(scene.TryTransferPointerCapture(5, target, scene));
        Assert.AreSame(target, scene.GetCapturedElement(5), "A cancelled change keeps the capture.");
        var canceled = 0; target.ContextCanceled += (_, _) => canceled++;
        Thread.Sleep(650); scene.AdvanceHold();
        scene.OnPointerMoved(Touch(PointerPhase.Moved, 60, 10));
        Assert.AreEqual(1, canceled, "A hold that moves on into another gesture cancels the context request.");
        scene.OnPointerReleased(Touch(PointerPhase.Released, 60, 10));
    }

    [TestMethod]
    public void ScrollGestureInertiaContinuesAfterAFastRelease()
    {
        var (scene, target) = Mount();
        using var _ = scene;
        DrawingGestures.SetScroll(target, true); DrawingGestures.SetIsScrollInertiaEnabled(target, true);
        Point? inertia = null; var steps = 0; var ended = 0;
        target.ScrollGestureInertiaStarting += (_, args) => inertia = args.Inertia;
        target.ScrollGesture += (_, _) => steps++;
        target.ScrollGestureEnded += (_, _) => ended++;
        scene.OnPointerPressed(Touch(PointerPhase.Pressed, 10, 90));
        for (var y = 80; y >= 20; y -= 10) { Thread.Sleep(8); scene.OnPointerMoved(Touch(PointerPhase.Moved, 10, y)); }
        var dragged = steps;
        scene.OnPointerReleased(Touch(PointerPhase.Released, 10, 20));
        Assert.IsNotNull(inertia); Assert.IsTrue(inertia.Value.Y > 0, "Dragging up scrolls content down with positive velocity.");
        Assert.AreEqual(0, ended, "The gesture is still moving.");
        for (var i = 0; i < 200 && ended == 0; i++) scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(16));
        Assert.IsTrue(steps > dragged, "Inertia keeps raising scroll steps.");
        Assert.AreEqual(1, ended, "The gesture ends once it comes to rest.");
    }
}
