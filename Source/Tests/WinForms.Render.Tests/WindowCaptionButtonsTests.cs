using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.PlatformInput;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.RenderSample.Views.Windows;
using MicroSugar.Mxui.WinForms;
using MicroSugar.Mxui.WinForms.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Point = MicroSugar.Mxui.Point;

namespace WinForms.Render.Tests;

[TestClass, DoNotParallelize]
public sealed class WindowCaptionButtonsTests
{
    [TestMethod]
    public void ShownNormalSizeWindowMaximizesFromNativeAndTemplatedCaptionPointer() => Sample((window, scene, group, paint) =>
    {
        var form = (Form)window.Handler!.PlatformView!.View!;
        form.Show(); Application.DoEvents();
        foreach (var drawing in new[] { false, true })
        {
            window.WindowState = WindowState.Normal;
            window.Model.DrawingButtons = drawing; form.PerformLayout(); form.Refresh(); Application.DoEvents();
            scene.Measure(window.TitleBarLayout.ContentBounds.Width, window.TitleBarHeight);
            scene.Arrange(new(0, 0, window.TitleBarLayout.ContentBounds.Width, window.TitleBarHeight));
            System.Drawing.Point point;
            Control targetHost;
            if (drawing)
            {
                var button = Part(group, "PART_MaximizeButton");
                var bounds = DrawingVisualGeometry.GetBounds(scene, button)!.Value;
                targetHost = (Control)window.TitleBarContent!.Handler!.PlatformView!.View!;
                point = targetHost.PointToScreen(new((int)((bounds.X + bounds.Width / 2) * form.DeviceDpi / 96d), (int)((bounds.Y + bounds.Height / 2) * form.DeviceDpi / 96d)));
            }
            else
            {
                Control? Find(Control root) => root.AccessibleName == "Mxui.TitleBar.Maximize" ? root : root.Controls.Cast<Control>().Select(Find).FirstOrDefault(c => c is not null);
                targetHost = Find(form)!;
                point = targetHost.PointToScreen(new(targetHost.Width / 2, targetHost.Height / 2));
            }
            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
            {
                var screen = Pack(point.X, point.Y);
                Assert.AreEqual((nint)9, SendMessage(form.Handle, 0x84, 0, screen), $"Caption hit for drawing={drawing}");
                Assert.AreEqual((nint)(-1), SendMessage(targetHost.Parent!.Handle, 0x84, 0, screen), "The maximize target's container must yield the hit instead of initiating a drag.");
                SendMessage(form.Handle, 0xA0, 9, screen);
                SendMessage(form.Handle, 0xA1, 9, screen);
                var client = form.PointToClient(point);
                SendMessage(form.Handle, 0x202, 0, Pack(client.X, client.Y));
                Application.DoEvents();
                Assert.AreEqual(FormWindowState.Maximized, form.WindowState, $"Pointer activation for drawing={drawing}");
                Assert.AreEqual(WindowState.Maximized, window.WindowState);
            }
        }
    });

    [TestMethod]
    public void OverlayInputProjectionPreservesTheTitleBandWithoutShiftingTheBody() => Sample((window, _, _, _) =>
    {
        window.InputRegion = new(new WindowShapeRectangle(new Rect(0, .5, 1, .5)));
        var separate = WindowInputRegions.InNativeClient(window)!;
        Assert.IsTrue(separate.Contains(new(.5, .01)));
        Assert.IsFalse(separate.Contains(new(.5, .51)));
        window.Model.OverlayTitleBar = true;
        var overlay = WindowInputRegions.InNativeClient(window)!;
        Assert.IsTrue(overlay.Contains(new(.5, .01)));
        Assert.IsTrue(overlay.Contains(new(.5, .51)));
        Assert.IsFalse(overlay.Contains(new(.5, .4)));
        window.InputRegion = null;
    });

    [TestMethod]
    public void OverlayAndFullScreenRestoreNativeLayoutAndWindowState() => Sample((window, _, group, paint) =>
    {
        var form = (Form)window.Handler!.PlatformView!.View!;
        var body = (Control)window.Content!.Handler!.PlatformView!.View!;
        var before = form.Bounds;
        var separateHeight = window.ClientHeight;
        Assert.IsTrue(body.Parent!.Top > 0);
        window.Model.OverlayTitleBar = true; form.PerformLayout();
        Assert.AreEqual(0, body.Parent.Top);
        Assert.IsTrue(window.ClientHeight > separateHeight);
        Assert.AreEqual((double)form.ClientSize.Height, window.ClientHeight * form.DeviceDpi / 96d, .1);
        window.Model.DrawingButtons = true; paint();
        window.Model.FullScreen = true; form.PerformLayout();
        Assert.IsTrue(window.IsFullScreen);
        Assert.AreEqual(Screen.FromControl(form).Bounds, form.Bounds);
        Assert.AreEqual(0d, window.TitleBarHeight);
        Assert.IsFalse(group.IsAvailable);
        window.OnKeyDown(new MicroSugar.Mxui.KeyEventArgs(Key.Escape));
        Assert.IsFalse(window.IsFullScreen);
        Assert.AreEqual(before, form.Bounds);
        Assert.AreEqual(WindowTitleBarLayoutMode.Overlay, window.TitleBarLayoutMode);
        Assert.IsTrue(window.TitleBarHeight > 0);
        Assert.IsTrue(group.IsAvailable);
        window.Model.OverlayTitleBar = false; form.PerformLayout();
        Assert.IsTrue(body.Parent.Top > 0);
        Assert.AreEqual(separateHeight, window.ClientHeight);
        window.WindowState = WindowState.Maximized;
        window.IsFullScreen = true; window.IsFullScreen = false;
        Assert.AreEqual(WindowState.Maximized, window.WindowState);
        Assert.AreEqual(FormWindowState.Maximized, form.WindowState);
    });

    [TestMethod]
    public void CompiledButtonsFollowCommandsVisibilityKeyboardAndNativeMode() => Sample((window, scene, group, paint) =>
    {
        Assert.AreEqual(WindowCaptionButtonMode.Native, window.CaptionButtonMode);
        Assert.IsFalse(group.IsAvailable);
        window.Model.DrawingButtons = true; paint();
        Assert.IsTrue(group.IsAvailable);
        Assert.AreEqual(WindowCaptionButtons.None, WindowTitleBarPolicy.NativeVisible(window));
        Assert.AreEqual(Rect.Zero, window.TitleBarLayout.CaptionButtonsBounds);
        var maximize = Part(group, "PART_MaximizeButton");
        Assert.AreSame(group.MaximizeRestoreCommand, maximize.Command);
        Assert.IsTrue(maximize.Command!.CanExecute(null));
        Assert.AreEqual(group.MaximizeText, maximize.AutomationName);
        maximize.Focus(); scene.OnKeyDown(new(Key.Enter)); scene.OnKeyUp(new(Key.Enter));
        Assert.AreEqual(WindowState.Maximized, window.WindowState);
        Assert.IsTrue(group.IsMaximized);
        Assert.AreEqual(group.RestoreText, maximize.AutomationName);
        group.MaximizeRestoreCommand.Execute(null);
        Assert.AreEqual(WindowState.Normal, window.WindowState);
        Assert.IsTrue(maximize.InvokeSemantic());
        Assert.AreEqual(WindowState.Maximized, window.WindowState);
        maximize.Focus(); scene.OnKeyDown(new(Key.Space)); scene.OnKeyUp(new(Key.Space));
        Assert.AreEqual(WindowState.Normal, window.WindowState);
        var rendering = RenderApplication.For(MxuiApplication.SharedApplication);
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
            Assert.AreEqual(WindowFeatureAvailability.Available, rendering.GetWindowCapabilities(window).GetAvailability(WindowFeatures.SnapLayouts));
        window.Model.EnableMaximize = false;
        Assert.IsFalse(maximize.IsInputEnabled);
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
            Assert.AreEqual(WindowFeatureAvailability.RequiresConfiguration, rendering.GetWindowCapabilities(window).GetAvailability(WindowFeatures.SnapLayouts));
        group.MaximizeRestoreCommand.Execute(null);
        Assert.AreEqual(WindowState.Normal, window.WindowState, "Direct ICommand execution must also honor the disabled policy.");
        window.Model.ShowMinimize = false;
        Assert.IsFalse(Part(group, "PART_MinimizeButton").IsVisible);
        var closing = 0;
        window.Closing += (_, e) => { closing++; e.Cancel = true; };
        group.CloseCommand.Execute(null);
        Assert.AreEqual(1, closing);
        Assert.IsTrue(group.IsAvailable, "A cancelled close keeps the scene attached.");
        window.Model.DrawingButtons = false; paint();
        Assert.IsFalse(group.IsAvailable);
        Assert.AreNotEqual(WindowCaptionButtons.None, WindowTitleBarPolicy.NativeVisible(window));
        Assert.IsTrue(window.TitleBarLayout.CaptionButtonsBounds.Width > 0);
    });

    [TestMethod]
    public void ThemeBindingsAlternateStyleAndTemplateReplacementHaveScopedOwnership() => Sample((window, scene, group, paint) =>
    {
        window.Model.DrawingButtons = true; paint();
        var button = Part(group, "PART_CloseButton");
        var glyph = (AntDesignWindowCaptionGlyph)button.Content!;
        Assert.AreSame(button.Foreground, glyph.StrokeBrush, "Owned button content must resolve its live ancestor binding.");
        window.Model.CustomCaptionStyle = true; paint();
        Assert.AreEqual(38d, button.Width);
        Assert.AreSame(button.Foreground, glyph.StrokeBrush);
        button.Foreground = new SolidColorBrush(Colors.Magenta);
        Assert.AreSame(button.Foreground, glyph.StrokeBrush);
        var oldTemplate = group.Template;
        group.Template = new DrawingControlTemplate(_ => new DrawingButton { Content = "Third-party caption", Command = group.CloseCommand });
        paint();
        Assert.IsInstanceOfType<DrawingButton>(group.TemplateRoot);
        Assert.IsNull(glyph.VisualParent);
        Assert.AreNotEqual(button.Foreground, glyph.StrokeBrush, "Replacing the template must release its source binding.");
        group.Template = oldTemplate; paint();
        Assert.AreNotSame(button, Part(group, "PART_CloseButton"));
        scene.Window = null;
        Assert.IsFalse(group.IsAvailable);
        Assert.IsFalse(group.CloseCommand.CanExecute(null));
        scene.Window = window; paint();
        Assert.IsTrue(group.IsAvailable, "Temporary unmounting is reversible.");
    });

    [TestMethod]
    public void MaximizeHitTargetUsesActualTemplateGeometryAndDisabledPolicy() => Sample((window, scene, group, paint) =>
    {
        window.Model.DrawingButtons = true; paint();
        var button = Part(group, "PART_MaximizeButton");
        var bounds = DrawingSemanticTree.GetBounds(scene, button)!.Value;
        var point = new Point(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
        Assert.IsTrue(scene.HitTestWindowMaximize(point));
        var host = (DrawingContentView)window.TitleBarContent!;
        var nativePoint = new Point(point.X + window.TitleBarLayout.ContentBounds.X + host.LayoutRect.X,
            point.Y + window.TitleBarLayout.ContentBounds.Y + host.LayoutRect.Y);
        Assert.IsNotNull(WindowCaptionInput.HitTest(window, nativePoint), "The native mount must publish the scene target in client DIPs.");
        scene.OnWindowCaptionPointer(PointerPhase.Pressed, point);
        scene.OnWindowCaptionPointer(PointerPhase.Released, point);
        Assert.AreEqual(WindowState.Maximized, window.WindowState);
        window.Model.EnableMaximize = false;
        Assert.IsFalse(scene.HitTestWindowMaximize(point));
        window.Model.EnableMaximize = true; window.Model.DrawingButtons = false;
        Assert.IsFalse(scene.HitTestWindowMaximize(point));
    });

    [TestMethod]
    public void HiddenHwndSnapRouteForwardsOneActivationCancelsCaptureAndLeavesOtherChildrenAlone() => Sta(() =>
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return;
        using var form = new Form { ClientSize = new(600, 300), ShowInTaskbar = false };
        using var container = new System.Windows.Forms.Panel { Bounds = new(0, 0, 300, 50) };
        using var source = new System.Windows.Forms.Panel { Dock = DockStyle.Fill };
        using var other = new System.Windows.Forms.Panel { Bounds = new(300, 0, 200, 50) };
        form.Controls.Add(container); container.Controls.Add(source); form.Controls.Add(other);
        _ = form.Handle; _ = container.Handle; _ = source.Handle; _ = other.Handle;
        var events = new List<PointerPhase>();
        var target = new WindowCaptionTarget(_ => true, (phase, _) => events.Add(phase), () => source.Handle);
        using var bridge = new WindowsCaptionInteraction(form.Handle, _ => target);
        var p = form.PointToScreen(new(20, 20)); var packed = Pack(p.X, p.Y);
        Assert.AreEqual((nint)9, SendMessage(form.Handle, 0x84, 0, packed));
        Assert.AreEqual((nint)(-1), SendMessage(source.Handle, 0x84, 0, packed));
        Assert.AreEqual((nint)(-1), SendMessage(container.Handle, 0x84, 0, packed));
        Assert.AreNotEqual((nint)(-1), SendMessage(other.Handle, 0x84, 0, packed));
        SendMessage(form.Handle, 0xA1, 9, packed);
        Assert.AreEqual(form.Handle, GetCapture());
        SendMessage(form.Handle, 0x202, 0, Pack(20, 20));
        Assert.AreEqual(1, events.Count(p => p == PointerPhase.Pressed));
        Assert.AreEqual(1, events.Count(p => p == PointerPhase.Released));
        Assert.AreEqual((nint)0, GetCapture());
        SendMessage(form.Handle, 0xA1, 9, packed); SendMessage(form.Handle, 0x1F, 0, 0);
        Assert.AreEqual(1, events.Count(p => p == PointerPhase.Cancelled));
        Assert.AreEqual((nint)0, GetCapture());
        bridge.Dispose(); bridge.Dispose();
        Assert.AreNotEqual((nint)9, SendMessage(form.Handle, 0x84, 0, packed));
    });

    private static DrawingButton Part(DrawingWindowCaptionButtons group, string name) =>
        (DrawingButton)DrawingTree.FindName(group.TemplateRoot!, name)!;
    private static void Sample(Action<TitleBarSampleWindow, DrawingScene, DrawingWindowCaptionButtons, Action> check) => Sta(() =>
    {
        var previous = MxuiApplication.IsInitialized ? MxuiApplication.SharedApplication : null;
        Form? form = null;
        try
        {
            _ = ApplicationBuilder.UseMxuiApp<TestApplication>().UseWinForms().UseRender().UseAntDesignTheme().Build();
            var window = new TitleBarSampleWindow();
            form = (Form)window.Handler!.PlatformView!.View!;
            form.PerformLayout(); window.Measure(1040, 820); window.Arrange(new(0, 0, 1040, 820));
            var scene = (DrawingScene)((DrawingContentView)window.TitleBarContent!).Content!;
            void Paint() => DrawingOffscreenRenderer.Render(scene.CreateRenderer(), new WinFormsDrawingSnapshotBackend(), new(new MicroSugar.Mxui.Size(1040, 48)));
            Paint();
            var header = scene.Children.OfType<TitleBarSampleHeader>().Single();
            var group = (DrawingWindowCaptionButtons)DrawingTree.FindName(header, "CaptionButtons")!;
            check(window, scene, group, Paint);
        }
        finally
        {
            form?.Dispose();
            typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
        }
    });
    private static void Sta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { action(); } catch (Exception e) { failure = e; } });
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(30)), "Hidden normal-size window test timed out.");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
    private sealed class TestApplication : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
    private static nint Pack(int x, int y) => (nint)((x & 0xFFFF) | (y & 0xFFFF) << 16);
    [DllImport("user32.dll")] private static extern nint SendMessage(nint hwnd, int message, nint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern nint GetCapture();
}
