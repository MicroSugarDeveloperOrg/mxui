using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.WinForms.DrawControls;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass, DoNotParallelize]
public sealed class MouseCaptureChordTests
{
    [TestMethod]
    [DataRow(0x0204, 0x0205, 0x0002, 0, MouseButton.Right)]
    [DataRow(0x0207, 0x0208, 0x0010, 0, MouseButton.Middle)]
    [DataRow(0x020B, 0x020C, 0x0020, 1, MouseButton.X1)]
    [DataRow(0x020B, 0x020C, 0x0040, 2, MouseButton.X2)]
    public void NativeSecondaryReleaseKeepsSliderCaptureUntilLeftRelease(
        int secondaryDown, int secondaryUp, int buttonState, int xButton, MouseButton secondary) => WithSurface((scene, surface, slider, outside) =>
    {
        var releaseOrder = new List<string>();
        using var released = DrawingTree.AddHandler(scene, DrawingInputRoutedEvents.PointerReleased, (_, args) =>
        {
            Assert.AreSame(slider, args.Source);
            Assert.AreSame(slider, args.OriginalSource);
            Assert.AreSame(slider, scene.GetCapturedElement(0));
            releaseOrder.Add(args.Pointer.Button.ToString());
        }, handledEventsToo: true);
        using var cancelled = DrawingTree.AddHandler(scene, DrawingInputRoutedEvents.PointerCancelled,
            (_, _) => releaseOrder.Add("cancelled"), handledEventsToo: true);
        using var lost = DrawingTree.AddHandler(slider, DrawingInputRoutedEvents.PointerCaptureLost,
            (_, _) => releaseOrder.Add("lost"));

        Send(surface, 0x0201, 1, SliderPoint(.25));
        Assert.AreEqual(surface.Handle, GetCapture());
        Send(surface, secondaryDown, (xButton << 16) | buttonState | 1, SliderPoint(.25));
        Send(surface, secondaryUp, (xButton << 16) | 1, SliderPoint(.25));
        Assert.AreEqual(surface.Handle, GetCapture(), "WinForms released the HWND while the left button remained down.");
        Assert.AreSame(slider, scene.GetCapturedElement(0));
        Assert.IsTrue(slider.IsDragging);
        CollectionAssert.AreEqual(new[] { secondary.ToString() }, releaseOrder);

        var previous = slider.Value;
        Send(surface, 0x0200, 1, SliderPoint(.8));
        Assert.IsGreaterThan(previous + 25, slider.Value);
        Assert.AreSame(outside, scene.HitTest(new Point(70, 90)));
        Send(surface, 0x0202, 0, new Point(70, 90));
        Assert.AreEqual((nint)0, GetCapture());
        Assert.IsNull(scene.GetCapturedElement(0));
        Assert.IsFalse(slider.IsDragging);
        CollectionAssert.AreEqual(new[] { secondary.ToString(), nameof(MouseButton.Left), "lost" }, releaseOrder);

        Point SliderPoint(double fraction)
        {
            var bounds = DrawingVisualGeometry.GetBounds(scene, slider)!.Value;
            return new(bounds.Left + fraction * bounds.Width, bounds.Top + bounds.Height / 2);
        }
    });

    [TestMethod]
    public void ReleasingLeftFirstKeepsNativeCaptureUntilTheRemainingRightRelease() => WithSurface((scene, surface, slider, _) =>
    {
        var events = Observe(scene, slider, out var handlers);
        using (handlers)
        {
            Send(surface, 0x0201, 1, new Point(70, 31));
            Send(surface, 0x0204, 3, new Point(70, 31));
            Send(surface, 0x0202, 2, new Point(100, 31));
            Assert.IsFalse(slider.IsDragging, "The primary drag is finished even though the chord is still captured.");
            Assert.AreEqual(surface.Handle, GetCapture());
            Assert.AreSame(slider, scene.GetCapturedElement(0));
            Send(surface, 0x0205, 0, new Point(70, 90));
            Assert.AreEqual((nint)0, GetCapture());
            Assert.IsNull(scene.GetCapturedElement(0));
            CollectionAssert.AreEqual(new[] { "Left", "Right", "lost" }, events);
        }
    });

    [TestMethod]
    public void NativeCaptureLossCancelsOnceAndSingleButtonClicksAndMenuStillWork() => WithSurface((scene, surface, slider, outside) =>
    {
        var events = Observe(scene, slider, out var handlers);
        using (handlers)
        {
            Send(surface, 0x0201, 1, new Point(70, 31));
            Send(surface, 0x0204, 3, new Point(70, 31));
            using var sibling = new Control();
            surface.Parent!.Controls.Add(sibling);
            SetCapture(sibling.Handle);
            Assert.AreEqual(sibling.Handle, GetCapture());
            Assert.IsNull(scene.GetCapturedElement(0));
            Assert.IsFalse(slider.IsDragging);
            // A previously queued release with left still held cannot claim capture back.
            Send(surface, 0x0205, 1, new Point(70, 31));
            Send(surface, 0x0202, 0, new Point(70, 31));
            Assert.AreEqual(sibling.Handle, GetCapture());
            Assert.IsTrue(events.Contains("cancelled"));
            Assert.AreEqual(1, events.Count(e => e == "cancelled"));
            Assert.AreEqual(1, events.Count(e => e == "lost"));
            Assert.HasCount(2, events);
            ReleaseCapture();
        }

        var clicks = 0;
        var context = 0;
        outside.Click += (_, _) => clicks++;
        using var menu = new DrawingContextMenu();
        menu.Items.Add(new DrawingMenuItem { Header = "Test action" });
        using var rightTapped = DrawingTree.AddHandler(outside, DrawingInputRoutedEvents.RightTapped,
            (_, _) => { context++; menu.Open(outside); });
        var point = new Point(70, 90);
        Send(surface, 0x0201, 1, point);
        Send(surface, 0x0202, 0, point);
        Assert.AreEqual(1, clicks);
        Send(surface, 0x0204, 2, point);
        Send(surface, 0x0205, 0, point);
        Assert.AreEqual(1, context);
        Assert.IsTrue(menu.IsOpen);
        Assert.AreEqual((nint)0, GetCapture());
    });

    private static List<string> Observe(DrawingScene scene, DrawingSlider slider, out IDisposable handlers)
    {
        var events = new List<string>();
        var released = DrawingTree.AddHandler(scene, DrawingInputRoutedEvents.PointerReleased,
            (_, args) => events.Add(args.Pointer.Button.ToString()), handledEventsToo: true);
        var cancelled = DrawingTree.AddHandler(scene, DrawingInputRoutedEvents.PointerCancelled,
            (_, _) => events.Add("cancelled"), handledEventsToo: true);
        var lost = DrawingTree.AddHandler(slider, DrawingInputRoutedEvents.PointerCaptureLost, (_, _) => events.Add("lost"));
        handlers = new InputHandlers(released, cancelled, lost);
        return events;
    }

    private sealed class InputHandlers(IDisposable released, IDisposable cancelled, IDisposable lost) : IDisposable
    {
        public void Dispose() { released.Dispose(); cancelled.Dispose(); lost.Dispose(); }
    }

    private static void WithSurface(Action<DrawingScene, Control, DrawingSlider, DrawingButton> verify)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                // Construct a real parent/child HWND on the test STA without showing a window.
                // SendMessage uses the same WndProc and capture APIs without moving the desktop mouse.
                using var form = new Form();
                _ = form.Handle;
                using var scene = new DrawingScene(null);
                using var styles = AntDesignStyles.Attach(scene);
                using var board = new DrawingCanvas();
                var slider = new DrawingSlider { Width = 220, Height = 30, Minimum = 0, Maximum = 100 };
                var outside = new DrawingButton { Width = 100, Height = 32 };
                DrawingCanvas.SetLeft(slider, 20);
                DrawingCanvas.SetTop(slider, 16);
                DrawingCanvas.SetLeft(outside, 20);
                DrawingCanvas.SetTop(outside, 74);
                board.Children.Add(slider);
                board.Children.Add(outside);
                scene.Content = board;
                using var mount = new WinFormsDrawingSceneMount(form, scene, new Rect(0, 0, 280, 120));
                var surface = form.Controls.Cast<Control>().Single();
                scene.Measure(280, 120);
                scene.Arrange(new Rect(0, 0, 280, 120));
                scene.UpdateLayout();
                verify(scene, surface, slider, outside);
            }
            catch (Exception e) { error = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
    }

    private static void Send(Control surface, int message, int state, Point point)
    {
        var scale = surface.DeviceDpi / 96d;
        var x = (int)Math.Round(point.X * scale);
        var y = (int)Math.Round(point.Y * scale);
        SendMessageW(surface.Handle, message, state, (y << 16) | (x & 0xffff));
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint SendMessageW(nint window, int message, nint state, nint point);
    [DllImport("user32.dll")]
    private static extern nint GetCapture();
    [DllImport("user32.dll")]
    private static extern nint SetCapture(nint window);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReleaseCapture();
}
