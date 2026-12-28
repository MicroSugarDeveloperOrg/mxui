using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Platform;
using MicroSugar.Mxui.WinUI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class WindowsTouchInputContractTests
{
    private static PointerRoutedEventArgs Touch(int id, double x = 50, double y = 50)
    {
        var e = new PointerRoutedEventArgs(); e.Pointer.PointerId = (uint)id;
        e.Pointer.PointerDeviceType = Microsoft.UI.Input.PointerDeviceType.Touch;
        e.Point.Position = (x, y); e.Point.Timestamp = 1234000;
        e.Point.Properties.Pressure = .75f; e.Point.Properties.ContactRect = (12, 8);
        return e; // No mouse left-button flag: this is a real touch contact contract.
    }
    [TestMethod]
    public void XamlTouchIdsEndIndependentlyAndNormalReleaseDoesNotCancel()
    {
        var root = new FrameworkElement(); var log = new List<PointerEventArgs>();
        using var input = new WinUIPointerInput(root, log.Add, consume: true);
        root.Send(PointerPhase.Pressed, Touch(7)); root.Send(PointerPhase.Pressed, Touch(9));
        root.Send(PointerPhase.Released, Touch(9)); root.Send(PointerPhase.Moved, Touch(7, 70));
        Assert.AreEqual(1, root.Captured.Count); Assert.IsTrue(root.Captured.Contains(7));
        Assert.AreEqual(PointerDeviceType.Touch, log[0].Device); Assert.AreEqual(MouseButton.Left, log[0].Button);
        Assert.AreEqual(1234d, log[0].Timestamp); Assert.AreEqual(.75d, log[0].Pressure); Assert.AreEqual(12d, log[0].ContactWidth);
        Assert.AreEqual(MouseButton.Left, log[2].Button); Assert.AreEqual(MouseButton.None, log[3].Button);
        root.Send(PointerPhase.Cancelled, Touch(7)); root.Send(PointerPhase.Released, Touch(7));
        Assert.AreEqual(1, log.Count(e => e.Phase == PointerPhase.Released));
        Assert.AreEqual(1, log.Count(e => e.Phase == PointerPhase.Cancelled)); Assert.AreEqual(0, root.Captured.Count);
    }
    [TestMethod]
    public void XamlMouseChordReportsBothReleasesBeforeNativeCaptureEnds()
    {
        var root = new FrameworkElement();
        var log = new List<PointerEventArgs>();
        using var input = new WinUIPointerInput(root, log.Add, consume: true);
        var mouse = Touch(17);
        mouse.Pointer.PointerDeviceType = Microsoft.UI.Input.PointerDeviceType.Mouse;
        void Send(PointerPhase phase, Microsoft.UI.Input.PointerUpdateKind kind)
        {
            mouse.Point.Properties.PointerUpdateKind = kind;
            root.Send(phase, mouse);
        }
        Send(PointerPhase.Pressed, Microsoft.UI.Input.PointerUpdateKind.LeftButtonPressed);
        Send(PointerPhase.Moved, Microsoft.UI.Input.PointerUpdateKind.RightButtonPressed);
        Send(PointerPhase.Moved, Microsoft.UI.Input.PointerUpdateKind.LeftButtonReleased);
        Assert.IsTrue(root.Captured.Contains(17));
        Send(PointerPhase.Released, Microsoft.UI.Input.PointerUpdateKind.RightButtonReleased);
        Assert.IsFalse(root.Captured.Contains(17));
        CollectionAssert.AreEqual(new[]
        {
            (PointerPhase.Pressed, MouseButton.Left), (PointerPhase.Pressed, MouseButton.Right),
            (PointerPhase.Released, MouseButton.Left), (PointerPhase.Released, MouseButton.Right),
        }, log.Select(e => (e.Phase, e.Button)).ToArray());
    }

    [TestMethod]
    public void XamlDisableUnloadFocusAndDisposeCancelContactsWithoutClicks()
    {
        var root = new FrameworkElement(); var log = new List<PointerEventArgs>();
        var input = new WinUIPointerInput(root, log.Add);
        root.Send(PointerPhase.Pressed, Touch(1)); root.IsHitTestVisible = false;
        root.IsHitTestVisible = true; root.Send(PointerPhase.Pressed, Touch(2)); root.Unload();
        root.Send(PointerPhase.Pressed, Touch(3)); FocusManager.Focused = null; root.LoseFocus(); root.DispatcherQueue.Drain();
        root.Send(PointerPhase.Pressed, Touch(4)); input.Dispose(); input.Dispose();
        root.Send(PointerPhase.Pressed, Touch(5));
        Assert.AreEqual(4, log.Count(e => e.Phase == PointerPhase.Cancelled));
        Assert.AreEqual(0, log.Count(e => e.Phase == PointerPhase.Released)); Assert.AreEqual(0, root.Captured.Count);
    }
    [TestMethod]
    public void XamlInternalFocusTransferAndUnhandledWheelKeepTheirOwners()
    {
        var root = new FrameworkElement(); var log = new List<PointerEventArgs>();
        using var input = new WinUIPointerInput(root, e => { log.Add(e); e.Handled = e.Phase == PointerPhase.WheelChanged && e.DeltaX == -120; }, consume: true);
        root.Send(PointerPhase.Pressed, Touch(1)); root.LoseFocus(); root.DispatcherQueue.Drain();
        Assert.AreEqual(1, root.Captured.Count, "The surface confirms settled focus loss itself.");
        var wheel = Touch(90); wheel.Pointer.PointerDeviceType = Microsoft.UI.Input.PointerDeviceType.Mouse;
        wheel.Point.Properties.MouseWheelDelta = 120;
        root.Send(PointerPhase.WheelChanged, wheel); Assert.IsFalse(wheel.Handled);
        // Native rightward tilt (+120) maps to Mxui DeltaX = -120 (positive is left/up, A68).
        wheel.Point.Properties.IsHorizontalMouseWheel = true; root.Send(PointerPhase.WheelChanged, wheel); Assert.IsTrue(wheel.Handled);
        Assert.IsNull(log[^1].Pressure); Assert.IsNull(log[^1].ContactWidth);
    }
    [TestMethod]
    public void XamlPenEraserRetainsButtonAndMetadataAcrossRelease()
    {
        var root = new FrameworkElement(); var log = new List<PointerEventArgs>();
        using var input = new WinUIPointerInput(root, log.Add);
        var pen = Touch(13); pen.Pointer.PointerDeviceType = Microsoft.UI.Input.PointerDeviceType.Pen;
        pen.Point.Properties.IsEraser = true; pen.Point.Properties.XTilt = -25; pen.Point.Properties.Twist = 90;
        root.Send(PointerPhase.Pressed, pen); pen.Point.IsInContact = false; root.Send(PointerPhase.Released, pen);
        Assert.AreEqual(PointerDeviceType.Eraser, log[1].Device); Assert.AreEqual(MouseButton.Right, log[1].Button);
        Assert.AreEqual(-25d, log[1].TiltX); Assert.AreEqual(90d, log[1].Twist); Assert.IsNull(log[1].ContactWidth);
    }
    [TestMethod]
    public void XamlTwoContactsReachTheExistingDrawingPinchRecognizer()
    {
        using var scene = new DrawingScene(); var box = new DrawingButton { Width = 300, Height = 300, Content = "Touch target" };
        scene.Children.Add(box); scene.Measure(400, 400); scene.Arrange(new(0, 0, 400, 400));
        box.Measure(300, 300); box.Arrange(new(0, 0, 300, 300)); scene.OnLoaded();
        DrawingGestures.SetPinch(box, true); var scales = new List<double>(); box.Pinch += (_, e) => scales.Add(e.Scale);
        var root = new FrameworkElement();
        using var input = new WinUIPointerInput(root, e =>
        {
            switch (e.Phase) { case PointerPhase.Pressed: scene.OnPointerPressed(e); break; case PointerPhase.Moved: scene.OnPointerMoved(e); break;
                case PointerPhase.Released: scene.OnPointerReleased(e); break; case PointerPhase.Cancelled: scene.OnPointerCancelled(e); break; }
        });
        root.Send(PointerPhase.Pressed, Touch(1, 50, 100)); root.Send(PointerPhase.Pressed, Touch(2, 150, 100));
        root.Send(PointerPhase.Moved, Touch(2, 250, 100));
        Assert.IsTrue(scales.Any(s => s >= 1.9)); input.Cancel(); Assert.AreEqual(0, scene.CaptureCount);
    }
    [TestMethod]
    public void XamlWindowDeactivationIsScopedAndRetiredRootsAreRemoved()
    {
        var first = new FrameworkElement(); first.XamlRoot!.Content = first;
        var second = new FrameworkElement(); second.XamlRoot!.Content = second;
        var a = new List<PointerEventArgs>(); var b = new List<PointerEventArgs>();
        using var one = new WinUIPointerInput(first, a.Add); using var two = new WinUIPointerInput(second, b.Add);
        first.Send(PointerPhase.Pressed, Touch(1)); second.Send(PointerPhase.Pressed, Touch(2));
        WinUIPointerInput.CancelWindow(first);
        Assert.AreEqual(1, a.Count(e => e.Phase == PointerPhase.Cancelled)); Assert.AreEqual(1, second.Captured.Count);
        second.Visibility = Visibility.Collapsed; Assert.AreEqual(0, second.Captured.Count);
        first.Unload(); first.XamlRoot.Content = second; first.Load(); first.Send(PointerPhase.Pressed, Touch(3));
        WinUIPointerInput.CancelWindow(first); Assert.AreEqual(1, first.Captured.Count);
        WinUIPointerInput.CancelWindow(second); Assert.AreEqual(0, first.Captured.Count);
    }
    [TestMethod]
    public void ContactCancellationIsAtomicWhenCallbacksReenterOrThrow()
    {
        var contacts = new WindowsPointerContacts(); var cancelled = new List<int>();
        for (var id = 1; id <= 3; id++) contacts.Deliver(new(PointerPhase.Pressed, PointerDeviceType.Touch) { PointerId = id }, _ => { });
        Assert.ThrowsExactly<InvalidOperationException>(() => contacts.Cancel(null, e =>
        { cancelled.Add(e.PointerId!.Value); contacts.Cancel(null, _ => Assert.Fail("Duplicate cancellation")); if (e.PointerId == 1) throw new InvalidOperationException(); }));
        CollectionAssert.AreEquivalent(new[] { 1, 2, 3 }, cancelled); Assert.AreEqual(0, contacts.Count);
    }
    [TestCategory("Performance")]
    [TestMethod]
    public void ContactMovesHaveNoTrackerAllocationMicrobenchmark()
    {
        var contacts = new WindowsPointerContacts(); Action<PointerEventArgs> report = _ => { };
        contacts.Deliver(new(PointerPhase.Pressed, PointerDeviceType.Touch) { PointerId = 1 }, report);
        var move = new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Touch) { PointerId = 1, X = 30, Y = 40 };
        var watch = System.Diagnostics.Stopwatch.StartNew(); var bytes = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 10000; i++) contacts.Deliver(move, report);
        bytes = GC.GetAllocatedBytesForCurrentThread() - bytes; watch.Stop(); Assert.AreEqual(0L, bytes);
        Console.WriteLine($"Windows contact tracker, 10000 moves: {watch.Elapsed.TotalMilliseconds:F3} ms / {bytes} B; fixture only, no device/P95 claim.");
    }
}
