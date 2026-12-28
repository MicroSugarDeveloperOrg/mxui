using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DrawingNativeEditorPopupContractTests
{
    private sealed class Fixture : IDisposable
    {
        internal readonly DrawingScene Scene = new(null);
        internal readonly DrawingButton Anchor = new() { Content = "Open", Width = 100, Height = 36 };
        internal readonly DrawingTextBox Outside = new() { Text = "outside editor", Width = 220, Height = 36 };
        internal readonly DrawingTextBox Inside = new() { Text = "popup editor", Width = 180, Height = 36 };
        internal readonly DrawingPopup Popup;
        private readonly IDisposable _styles;
        internal int PointerEvents;
        internal Fixture()
        {
            var content = new DrawingCanvas();
            DrawingCanvas.SetLeft(Anchor, 20); DrawingCanvas.SetTop(Anchor, 20);
            DrawingCanvas.SetLeft(Outside, 900); DrawingCanvas.SetTop(Outside, 40);
            content.Children.Add(Anchor); content.Children.Add(Outside); Scene.Content = content;
            _styles = AntDesignStyles.Attach(Scene);
            Popup = new() { PlacementTarget = Anchor, Content = Inside, MatchTargetWidth = false };
            Anchor.LogicalOnlyChildren.Add(Popup);
            Inside.PointerPressed += (_, _) => PointerEvents++;
            Outside.PointerPressed += (_, _) => PointerEvents++;
            Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty); Layout();
        }
        internal void Layout() { Scene.Measure(1280, 840); Scene.Arrange(new(0, 0, 1280, 840)); Scene.UpdateLayout(); }
        internal void Open()
        {
            Anchor.Focus(); Popup.IsOpen = true; Layout(); Settle(); Inside.Focus();
        }
        internal void Settle() { Scene.Animations.Tick(TimeSpan.FromSeconds(1)); Layout(); }
        internal PointerEventArgs Press(IDrawingElement target)
        {
            var bounds = DrawingVisualGeometry.GetBounds(Scene, target)!.Value;
            return new(PointerPhase.Pressed, PointerDeviceType.Mouse)
            { X = bounds.X + bounds.Width / 2, Y = bounds.Y + bounds.Height / 2, Button = MouseButton.Left, PointerId = 17 };
        }
        internal bool Preview(IDrawingElement target) => ((IDrawingNativePointerPreview)Scene).PreviewNativePointerPressed(Press(target));
        public void Dispose() { _styles.Dispose(); Scene.Dispose(); }
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void OutsideEditorDismissUsesCommonPassThroughPolicyWithoutDrawingCapture(bool passThrough)
    {
        using var f = new Fixture(); f.Popup.OverlayDismissEventPassThrough = passThrough; f.Open();
        IDisposable? close = null; f.Popup.Closing += (_, e) => close = e.GetDeferral();
        Assert.AreEqual(!passThrough, f.Preview(f.Outside));
        Assert.IsFalse(f.Popup.IsOpen); Assert.AreSame(f.Anchor, f.Scene.FocusedElement);
        Assert.AreEqual(0, f.PointerEvents); Assert.AreEqual(0, f.Scene.CaptureCount);
        if (passThrough) Assert.IsTrue(f.Outside.Focus(), "The allowed browser focus callback follows the preview.");
        close?.Dispose(); f.Settle();
        Assert.AreSame(passThrough ? (IDrawingElement)f.Outside : f.Anchor, f.Scene.FocusedElement,
            "Completing the exit animation cannot steal a newly accepted outside editor's focus.");
        Assert.AreEqual("outside editor", f.Outside.Text); Assert.AreEqual("popup editor", f.Inside.Text);
    }

    [TestMethod]
    public void InsideEditorAndExplicitInputDomainKeepThePopupOpen()
    {
        using var f = new Fixture(); f.Open();
        Assert.IsFalse(f.Preview(f.Inside)); Assert.IsTrue(f.Popup.IsOpen);
        Assert.AreSame(f.Inside, f.Scene.FocusedElement); Assert.AreEqual(0, f.PointerEvents); Assert.AreEqual(0, f.Scene.CaptureCount);
        f.Popup.OverlayInputPassThroughElement = f.Outside;
        Assert.IsFalse(f.Preview(f.Outside)); Assert.IsTrue(f.Popup.IsOpen);
    }

    [TestMethod]
    public void NonDismissingPopupAllowsInputWhileModalPolicyBlocksIt()
    {
        using var f = new Fixture(); f.Popup.IsLightDismissEnabled = false; f.Open();
        Assert.IsFalse(f.Preview(f.Outside)); Assert.IsTrue(f.Popup.IsOpen);
        f.Popup.Close(false); f.Settle(); f.Popup.Content = null;
        using var modal = new DrawingOverlayPopup { Content = f.Inside, IsModal = true, IsLightDismissEnabled = false, Width = 320, Height = 180 };
        Assert.IsTrue(modal.Show(f.Anchor)); f.Settle();
        Assert.IsTrue(f.Preview(f.Outside)); Assert.IsTrue(modal.IsOpen);
        Assert.AreEqual(0, f.PointerEvents); Assert.AreEqual(0, f.Scene.CaptureCount);
        modal.Close(false); f.Settle();
    }

    [TestMethod]
    public void InvalidOrNonPrimaryPressesDoNotDismissAndRetiredScenesConsumeStaleInput()
    {
        using var f = new Fixture(); f.Open(); var press = f.Press(f.Outside);
        Assert.IsFalse(f.Scene.PreviewNativePointerPressed(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = press.X, Y = press.Y, Button = MouseButton.Left }));
        Assert.IsFalse(f.Scene.PreviewNativePointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = press.X, Y = press.Y, Button = MouseButton.Right }));
        Assert.IsFalse(f.Scene.PreviewNativePointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = double.NaN, Y = press.Y, Button = MouseButton.Left }));
        Assert.IsTrue(f.Popup.IsOpen);
        f.Scene.Dispose(); Assert.IsTrue(f.Scene.PreviewNativePointerPressed(press));
    }

    [TestMethod]
    public void ClosedRetainedPopupPreviewMicrobenchmark()
    {
        using var f = new Fixture(); f.Open(); f.Popup.Close(false); f.Settle();
        var press = f.Press(f.Outside); var watch = System.Diagnostics.Stopwatch.StartNew();
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        var consumed = false;
        for (var i = 0; i < 2000; i++) consumed |= f.Scene.PreviewNativePointerPressed(press);
        bytes = GC.GetAllocatedBytesForCurrentThread() - bytes; watch.Stop();
        Assert.IsFalse(consumed);
        Console.WriteLine($"Native editor preview, closed retained popup, 2000 checks: {watch.Elapsed.TotalMilliseconds:F3} ms / {bytes} B; managed fixture only, not browser/P95.");
    }
}
