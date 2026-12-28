using Cairo = MicroSugar.Mxui.GTK.Native.Cairo.Drawing;
using System.Reflection;
using MicroSugar.Mxui.GTK;
using NativeScrollViewport = MicroSugar.Mxui.GTK.ScrollViewport;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
[DoNotParallelize]
public class GtkWindowLifecycleTests
{
    public TestContext TestContext { get; set; } = null!;
    static void InitializeGtk()
    {
        Gtk3DpiInterop.TryEnablePerMonitorAwareness();
        try { Gtk.Application.Init(); }
        catch (DllNotFoundException e) { Assert.Inconclusive("A GTK3 native runtime is required: " + e.Message); }
        catch (TypeInitializationException e) when (e.InnerException is DllNotFoundException)
        { Assert.Inconclusive("A GTK3 native runtime is required: " + e.InnerException.Message); }
    }

    static object? Invoke(WindowHandler handler, string method, params object?[] args)
        => typeof(WindowHandler).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(handler, args);

    [TestMethod]
    [TestCategory("GtkDisplay")]
    public void RoundedLayoutKeepsNestedEdgesAdjacentAndAllowsOverflow()
    {
        InitializeGtk();
        using var window = new Gtk.Window("GTK nested layout regression");
        using var host = new MicroSugar.Mxui.GTK.Layout();
        using var parent = new MicroSugar.Mxui.GTK.Layout();
        using var fill = new MicroSugar.Mxui.GTK.Layout();
        using var left = new MicroSugar.Mxui.GTK.Layout();
        using var right = new MicroSugar.Mxui.GTK.Layout();
        using var overflow = new MicroSugar.Mxui.GTK.Layout();
        window.SetDefaultSize(240, 180);
        window.Add(host);
        host.Add(parent);
        parent.Add(fill);
        fill.Add(left);
        fill.Add(right);
        fill.Add(overflow);
        try
        {
            window.ShowAll();
            SettleWindow();
            var factor = Dpi.FactorOf(host);
            Rect Frame(double x, double y, double w, double h) =>
                new Rect(x / factor, y / factor, w / factor, h / factor);
            parent.SetChildFrame(fill, Frame(0, 0, 100, 80.2));
            fill.SetChildFrame(left, Frame(0, 0, 40.25, 80.2));
            fill.SetChildFrame(right, Frame(40.25, 0, 59.75, 80.2));
            fill.SetChildFrame(overflow, Frame(-4, -3, 110, 88));
            // Moving the fractional origin leaves the parent's allocation unchanged.
            foreach (var (x, split) in new[] { (10.1, 50), (10.4, 51), (10.1, 50) })
            {
                host.SetChildFrame(parent, Frame(x, 20.4, 100, 80.2));
                SettleWindow();
                var root = N3.Allocation.Bounds(host.Handle);
                var bounds = N3.Allocation.Bounds(parent.Handle);
                Assert.AreEqual((root.X + 10, root.Y + 20, 100, 81), bounds);
                Assert.AreEqual(bounds, N3.Allocation.Bounds(fill.Handle));
                Assert.AreEqual((bounds.X, bounds.Y, split - 10, 81), N3.Allocation.Bounds(left.Handle));
                Assert.AreEqual((root.X + split, bounds.Y, 110 - split, 81), N3.Allocation.Bounds(right.Handle));
                Assert.AreEqual((bounds.X - 4, bounds.Y - 3, 110, 88), N3.Allocation.Bounds(overflow.Handle));
            }
        }
        finally { window.Destroy(); }
    }

    [TestMethod]
    [TestCategory("GtkDisplay")]
    public void OwnerMapsToTransientForAndCanDetachWithoutClosingItsOwner()
    {
        InitializeGtk();
        var previous = MxuiApplication.SharedApplication;
        try
        {
            ApplicationBuilder.UseMxuiApp(() => new ScrollTestApplication())
                .Use(() => new ApplicationLifeCycle()).UseDispatcher<MxuiDispatcher>()
                .UseViewHandler(() => new ViewHandlerProvider()).Build();
            using var owner = new Window(); using var owned = new Window { Owner = owner };
            var native = (N3.Window)owned.Handler!.PlatformView!.View!;
            var ownerNative = (N3.Window)owner.Handler!.PlatformView!.View!;
            Assert.AreEqual(ownerNative.Handle, A3.gtk_window_get_transient_for(native.Handle)); Assert.IsTrue(((INativeWindowOwner)owned.Handler!).HasNativeOwner);
            owned.Owner = null;
            Assert.AreEqual(IntPtr.Zero, A3.gtk_window_get_transient_for(native.Handle)); Assert.IsFalse(((INativeWindowOwner)owned.Handler!).HasNativeOwner);
            owned.Owner = owner; Assert.AreEqual(ownerNative.Handle, A3.gtk_window_get_transient_for(native.Handle));
        }
        finally { typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous); }
    }

    [TestMethod]
    [TestCategory("GtkDisplay")]
    public void WidthAndHeightResizeAShownWindowAndKeepTheOtherDimension()
    {
        InitializeGtk();
        var previous = MxuiApplication.SharedApplication;
        try
        {
            ApplicationBuilder.UseMxuiApp(() => new ScrollTestApplication())
                .Use(() => new ApplicationLifeCycle()).UseDispatcher<MxuiDispatcher>()
                .UseViewHandler(() => new ViewHandlerProvider()).Build();
            using var content = new Border();
            using var window = new Window { Width = 420, Height = 300, Content = content };
            var contentNative = (Gtk.Widget)content.Handler!.PlatformView!.View!;
            var native = (Gtk.Window)window.Handler!.PlatformView!.View!;
            window.Show();
            try
            {
                bool Settle(Func<bool> done)
                {
                    var deadline = System.Diagnostics.Stopwatch.StartNew();
                    while (!done() && deadline.ElapsedMilliseconds < 3000) { Pump(); Thread.Sleep(5); }
                    return done();
                }
                int Width() { native.GetSize(out var width, out _); return width; }
                int Height() { native.GetSize(out _, out var height); return height; }
                Assert.IsTrue(Settle(() => native.IsMapped && Height() == Dpi.ToPixel(300, native)), "The initial default size applies on first map.");

                window.Height = 380;
                Assert.IsTrue(Settle(() => Height() == Dpi.ToPixel(380, native)),
                    $"A shown GTK3 window must follow Height; actual {Height()}px, expected {Dpi.ToPixel(380, native)}px.");
                Assert.AreEqual(Dpi.ToPixel(420, native), Width(), "Changing Height keeps the current width.");
                Assert.IsTrue(Settle(() => contentNative.AllocatedHeight == Dpi.ToPixel(380, native)),
                    $"The content allocation must follow the final native size; actual {contentNative.AllocatedHeight}px.");

                window.Width = 500;
                Assert.IsTrue(Settle(() => Width() == Dpi.ToPixel(500, native)), "A shown GTK3 window must follow Width.");
                Assert.AreEqual(Dpi.ToPixel(380, native), Height());
            }
            finally { window.Close(); Pump(); }
        }
        finally { typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous); }
    }

    [TestMethod]
    [TestCategory("GtkDisplay")]
    public void CssCleanupIsSafeAfterNativeWindowDestructionAndCanRepeat()
    {
        InitializeGtk();
        var handler = new WindowHandler();
        using var window = new Gtk.Window("GTK lifecycle regression");
        Invoke(handler, "ApplyFontDpi", window);
        if (System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows))
            Assert.IsNotNull(typeof(WindowHandler).GetField("_fontDpiProvider", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(handler),
                "The font provider must be installed before exercising destruction cleanup.");
        Invoke(handler, "ApplyCss", window, "window { background-color: #ffffff; }");
        window.Destroy();
        for (var repeat = 0; repeat < 2; repeat++)
        {
            Invoke(handler, "ClearFontDpi");
            Invoke(handler, "ApplyCss", window, null);
        }
        Assert.IsNull(typeof(WindowHandler).GetField("_fontDpiProvider", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(handler));
        Assert.IsNull(typeof(WindowHandler).GetField("_backgroundProvider", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(handler));
    }

    [TestMethod]
    [TestCategory("GtkDisplay")]
    public void ViewportRetainsAncestorBackdropAndOverflowAfterResizeAndRemap()
    {
        InitializeGtk();
        using var window = new Gtk.Window("GTK viewport regression");
        using var css = new Gtk.CssProvider();
        css.LoadFromData("window { background-image: none; background-color: #ffffff; }");
        window.StyleContext.AddProvider(css, Gtk.StyleProviderPriority.Application);
        using var scroller = new Gtk.ScrolledWindow(null, null);
        using var viewport = new NativeScrollViewport();
        using var content = new MicroSugar.Mxui.GTK.Layout();
        content.SetSizeRequest(100, ScrollViewerHandler.ContentExtentToPixel(1334, 1.5));
        viewport.Add(content); scroller.Add(viewport); window.Add(scroller);
        scroller.HscrollbarPolicy = Gtk.PolicyType.Never;
        scroller.VscrollbarPolicy = Gtk.PolicyType.Automatic;
        window.SetDefaultSize(240, 300); window.ShowAll();
        try
        {
            for (var repeat = 0; repeat < 3; repeat++)
            {
                Pump();
                Assert.IsTrue(scroller.Vadjustment.Upper > scroller.Vadjustment.PageSize);
                scroller.Vadjustment.Value = 100;
                Assert.AreEqual(100d, scroller.Vadjustment.Value);
                var deadline = System.Diagnostics.Stopwatch.StartNew();
                while (deadline.ElapsedMilliseconds < 150) { Pump(); Thread.Sleep(1); }
                using var pixels = new Cairo.ImageSurface(Cairo.Format.Argb32, viewport.AllocatedWidth, viewport.AllocatedHeight);
                using (var cr = new Cairo.Context(pixels)) viewport.Draw(cr);
                pixels.Flush();
                // Sample an empty area, not a child or a native scrollbar.
                var offset = 10 * pixels.Stride + 10 * 4;
                Assert.AreEqual(unchecked((int)0xffffffff), System.Runtime.InteropServices.Marshal.ReadInt32(pixels.DataPtr, offset));
                if (OperatingSystem.IsWindows())
                {
                    var handle = CaptureWindow(window.Window.Handle, 0, 0, 40, 40);
                    Assert.AreNotEqual(nint.Zero, handle);
                    using var capture = new Gdk.Pixbuf(handle);
                    var nativeOffset = 10 * capture.Rowstride + 10 * capture.NChannels;
                    for (var channel = 0; channel < 3; channel++)
                        Assert.AreEqual((byte)255, System.Runtime.InteropServices.Marshal.ReadByte(capture.Pixels, nativeOffset + channel),
                            "The actual native viewport must retain its ancestor's white background.");
                }
                window.Hide(); window.Resize(240, repeat == 0 ? 1400 : 650); window.ShowAll();
            }
        }
        finally { window.Destroy(); }
    }

    [TestMethod]
    [TestCategory("GtkDisplay")]
    public void ViewportPaintsNativeChildrenAboveBackdropAfterResizeAndRemap()
    {
        InitializeGtk();
        using var window = new Gtk.Window("GTK viewport child regression");
        using var host = new MicroSugar.Mxui.GTK.Layout();
        using var css = new Gtk.CssProvider();
        css.LoadFromData("window { background-image: none; background-color: #ffffff; } button { background-image: none; background-color: #ff0000; border: none; box-shadow: none; }");
        window.StyleContext.AddProvider(css, Gtk.StyleProviderPriority.Application);
        using var scroller = new Gtk.ScrolledWindow(null, null);
        using var viewport = new NativeScrollViewport();
        using var content = new MicroSugar.Mxui.GTK.Layout();
        using var row = new MicroSugar.Mxui.GTK.Layout();
        using var button = new Gtk.Button("Visible native item");
        button.StyleContext.AddProvider(css, Gtk.StyleProviderPriority.Application);
        row.Add(button); row.SetChildFrame(button, new Rect(10, 10, 120, 40));
        content.Add(row); content.SetChildFrame(row, new Rect(0, 0, 200, 80));
        content.SetSizeRequest(200, ScrollViewerHandler.ContentExtentToPixel(1334, 1.5));
        viewport.Add(content); scroller.Add(viewport); host.Add(scroller);
        host.SetChildFrame(scroller, new Rect(0, 80, 160, 180)); window.Add(host);
        window.SetDefaultSize(240, 300); window.ShowAll();
        try
        {
            for (var repeat = 0; repeat < 3; repeat++)
            {
                Pump();
                Assert.IsTrue(button.Visible && button.IsMapped);
                Assert.IsTrue(button.AllocatedWidth > 1 && button.AllocatedHeight > 1);
                // Exercise the real GdkWindow/pixel-cache path, not just Widget.Draw
                // into an image surface (which bypasses GTK's native cache).
                var deadline = System.Diagnostics.Stopwatch.StartNew();
                while (deadline.ElapsedMilliseconds < 150) { Pump(); Thread.Sleep(1); }
                if (OperatingSystem.IsWindows())
                {
                    var handle = CaptureWindow(viewport.BinWindow.Handle, 0, 0, 200, 120);
                    Assert.AreNotEqual(nint.Zero, handle);
                    using var capture = new Gdk.Pixbuf(handle);
                    var nativeRed = false;
                    for (var y = 0; y < capture.Height && !nativeRed; y++)
                        for (var x = 0; x < capture.Width; x++)
                        {
                            var offset = y * capture.Rowstride + x * capture.NChannels;
                            if (System.Runtime.InteropServices.Marshal.ReadByte(capture.Pixels, offset) > 240 &&
                                System.Runtime.InteropServices.Marshal.ReadByte(capture.Pixels, offset + 1) < 15 &&
                                System.Runtime.InteropServices.Marshal.ReadByte(capture.Pixels, offset + 2) < 15)
                            { nativeRed = true; break; }
                        }
                    Assert.IsTrue(nativeRed, "Native viewport cache must retain visible child pixels after resize/remap.");
                }
                using var pixels = new Cairo.ImageSurface(Cairo.Format.Argb32, viewport.AllocatedWidth, viewport.AllocatedHeight);
                using (var cr = new Cairo.Context(pixels)) viewport.Draw(cr);
                pixels.Flush();
                var red = false;
                for (var y = 0; y < Math.Min(120, pixels.Height) && !red; y++)
                    for (var x = 0; x < Math.Min(200, pixels.Width); x++)
                        if (System.Runtime.InteropServices.Marshal.ReadInt32(pixels.DataPtr, y * pixels.Stride + x * 4) == unchecked((int)0xffff0000))
                        { red = true; break; }
                Assert.IsTrue(red, "The real native button must paint above the viewport backdrop, not disappear into a blank surface.");
                window.Hide(); window.Resize(240, repeat == 0 ? 1400 : 650); window.ShowAll();
            }
        }
        finally { window.Destroy(); }
    }

    static void Pump()
    {
        for (var i = 0; i < 100 && Gtk.Application.EventsPending(); i++) Gtk.Application.RunIteration(false);
    }

    [System.Runtime.InteropServices.DllImport("libgdk-3-0.dll", EntryPoint = "gdk_pixbuf_get_from_window")]
    static extern nint CaptureWindow(nint window, int x, int y, int width, int height);

    [TestMethod]
    [TestCategory("GtkDisplay")]
    public void FrameworkScrollViewerKeepsNavigationVisibleAfterMountScrollAndRemap()
    {
        InitializeGtk();
        var previousApplication = MxuiApplication.SharedApplication;
        ApplicationBuilder.UseMxuiApp<ScrollTestApplication>()
            .Use(() => new ApplicationLifeCycle()).UseViewHandler(() => new ViewHandlerProvider()).Build();
        using var shell = new MicroSugar.Mxui.Window { Width = 600, Height = 400 };
        var scroller = new MicroSugar.Mxui.ScrollViewer { Width = 180, Height = 260,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var navigation = new MicroSugar.Mxui.StackPanel { Spacing = 6 };
        var buttons = new List<MicroSugar.Mxui.Button>();
        for (var index = 0; index < 30; index++)
        {
            var button = new MicroSugar.Mxui.Button { Content = "Navigation " + index, Width = 164, Height = 40 };
            buttons.Add(button); navigation.Children.Add(button);
        }
        scroller.Children.Add(navigation);
        var root = new MicroSugar.Mxui.StackPanel();
        root.Children.Add(new MicroSugar.Mxui.Button { Content = "Toolbar", Height = 80 });
        root.Children.Add(scroller); shell.Content = root;
        var window = (Gtk.Window)shell.Handler!.PlatformView!.View!;
        using var css = new Gtk.CssProvider();
        css.LoadFromData("button { background-image: none; background-color: #ff0000; border: none; box-shadow: none; }");
        foreach (var button in buttons)
            ((Gtk.Button)button.Handler!.PlatformView!.View!).StyleContext.AddProvider(css, Gtk.StyleProviderPriority.Application);
        window.ShowAll();
        try
        {
            var deadline = System.Diagnostics.Stopwatch.StartNew();
            while (deadline.ElapsedMilliseconds < 250) { Pump(); Thread.Sleep(1); }
            var nativeNavigation = (MicroSugar.Mxui.GTK.Layout)navigation.Handler!.PlatformView!.View!;
            TestContext.WriteLine($"Navigation: {navigation.LayoutRect}, native {nativeNavigation.Allocation}, mapped {nativeNavigation.IsMapped}");
            foreach (var button in buttons.Take(3))
            {
                var native = (Gtk.Button)button.Handler!.PlatformView!.View!;
                TestContext.WriteLine($"Button: {button.LayoutRect}, native {native.Allocation}, mapped {native.IsMapped}");
                Assert.IsTrue(native.Visible && native.IsMapped);
                Assert.IsTrue(native.AllocatedWidth > 1 && native.AllocatedHeight > 1);
            }
            var nativeScroller = (Gtk.ScrolledWindow)scroller.Handler!.PlatformView!.View!;
            var viewport = nativeScroller.Child;
            Assert.IsInstanceOfType<NativeScrollViewport>(viewport);
            for (var repeat = 0; repeat < 3; repeat++)
            {
                deadline.Restart();
                while (deadline.ElapsedMilliseconds < 150) { Pump(); Thread.Sleep(1); }
                if (OperatingSystem.IsWindows())
                {
                    TestContext.WriteLine($"Iteration {repeat}: scroller={nativeScroller.IsMapped}, viewport={viewport.IsMapped}, bin={viewport.BinWindow.IsViewable}/{viewport.BinWindow.IsVisible} {viewport.BinWindow.Width}x{viewport.BinWindow.Height}, view={viewport.ViewWindow.IsViewable}, allocation={viewport.Allocation}");
                    Assert.IsTrue(viewport.BinWindow.IsVisible && viewport.BinWindow.IsViewable,
                        "The mapped viewport must restore its internal content window after mounting/remapping.");
                    Assert.IsTrue(viewport.TranslateCoordinates(window, 0, 0, out var originX, out var originY));
                    var handle = CaptureWindow(window.Window.Handle, originX, originY, 200, 120);
                    Assert.AreNotEqual(nint.Zero, handle);
                    using var capture = new Gdk.Pixbuf(handle);
                    var nativeRed = false;
                    for (var y = 0; y < capture.Height && !nativeRed; y++)
                        for (var x = 0; x < capture.Width; x++)
                        {
                            var offset = y * capture.Rowstride + x * capture.NChannels;
                            if (System.Runtime.InteropServices.Marshal.ReadByte(capture.Pixels, offset) > 240 &&
                                System.Runtime.InteropServices.Marshal.ReadByte(capture.Pixels, offset + 1) < 15 &&
                                System.Runtime.InteropServices.Marshal.ReadByte(capture.Pixels, offset + 2) < 15)
                            { nativeRed = true; break; }
                        }
                    Assert.IsTrue(nativeRed, "Framework navigation buttons must remain painted in the native viewport.");
                }
                window.Hide(); window.Resize(600, repeat == 0 ? 1100 : 400); window.ShowAll();
                nativeScroller.Vadjustment.Value = 100;
            }
        }
        finally
        {
            window.Destroy();
            typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!
                .SetValue(null, previousApplication);
        }
    }

    sealed class ScrollTestApplication : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }

    [TestMethod]
    [TestCategory("GtkDisplay")]
    public void ViewportCancelsPendingRestoreWhenHiddenOrDestroyed()
    {
        InitializeGtk();
        using var window = new Gtk.Window("GTK pending restore regression");
        using var viewport = new NativeScrollViewport();
        var source = typeof(NativeScrollViewport).GetField("_restoreSource", BindingFlags.Instance | BindingFlags.NonPublic)!;
        window.Add(viewport); window.ShowAll();
        Assert.AreNotEqual(0u, (uint)source.GetValue(viewport)!);
        window.Hide();
        Assert.AreEqual(0u, (uint)source.GetValue(viewport)!);
        window.ShowAll();
        Assert.AreNotEqual(0u, (uint)source.GetValue(viewport)!);
        window.Destroy();
        Assert.AreEqual(0u, (uint)source.GetValue(viewport)!);
        Pump();
    }

    [TestMethod]
    [TestCategory("GtkDisplay")]
    public void FrameworkMaximizeRetainsNativeFramePosition()
    {
        if (!OperatingSystem.IsWindows()) return;
        InitializeGtk();
        using var baseline = new Gtk.Window("GTK native maximization baseline");
        baseline.SetPosition(Gtk.WindowPosition.Center);
        baseline.SetDefaultSize(400, 300); baseline.ShowAll();
        SettleWindow(); baseline.Maximize(); SettleWindow();
        Assert.IsTrue((baseline.Window.State & Gdk.WindowState.Maximized) != 0);
        var expected = FrameBounds(baseline);
        baseline.GetPosition(out var baselineX, out var baselineY);
        TestContext.WriteLine($"Native baseline position={baselineX},{baselineY}; visible frame={expected.Left},{expected.Top},{expected.Right},{expected.Bottom}");
        baseline.Hide();

        var previousApplication = MxuiApplication.SharedApplication;
        ApplicationBuilder.UseMxuiApp<ScrollTestApplication>()
            .Use(() => new ApplicationLifeCycle()).UseViewHandler(() => new ViewHandlerProvider()).Build();
        using var shell = new MicroSugar.Mxui.Window { Width = 400, Height = 300 };
        var window = (Gtk.Window)shell.Handler!.PlatformView!.View!;
        try
        {
            window.ShowAll(); SettleWindow();
            for (var repeat = 0; repeat < 2; repeat++)
            {
                window.Maximize(); SettleWindow();
                Assert.IsTrue((window.Window.State & Gdk.WindowState.Maximized) != 0);
                var actual = FrameBounds(window);
                window.GetPosition(out var x, out var y);
                TestContext.WriteLine($"Framework position={x},{y}; core={shell.X},{shell.Y}; visible frame={actual.Left},{actual.Top},{actual.Right},{actual.Bottom}");
                Assert.AreEqual(expected.Left, actual.Left, "Platform location feedback must not move a maximized window rightward.");
                Assert.AreEqual(expected.Top, actual.Top, "Platform location feedback must not leave a gap above a maximized window.");
                Assert.AreEqual(expected.Right, actual.Right);
                Assert.AreEqual(expected.Bottom, actual.Bottom);
                window.Unmaximize(); SettleWindow();
            }
            // Explicit placement must still work; negative virtual-desktop
            // positions and returning to (0,0) are both valid, not size values.
            shell.X = -120; shell.Y = -40; SettleWindow();
            window.GetPosition(out var negativeX, out var negativeY);
            Assert.AreEqual(Dpi.PositionToPixel(-120, window), negativeX);
            Assert.AreEqual(Dpi.PositionToPixel(-40, window), negativeY);
            shell.X = 0; shell.Y = 0; SettleWindow();
            window.GetPosition(out var originX, out var originY);
            Assert.AreEqual(0, originX); Assert.AreEqual(0, originY);
        }
        finally
        {
            window.Destroy(); baseline.Destroy();
            typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!
                .SetValue(null, previousApplication);
        }
    }

    [TestMethod]
    [TestCategory("GtkDisplay")]
    public void InitialDpiCorrectionDoesNotReplayGeometryAfterShow()
    {
        InitializeGtk();
        var previous = MxuiApplication.SharedApplication;
        ApplicationBuilder.UseMxuiApp<ScrollTestApplication>()
            .Use(() => new ApplicationLifeCycle()).UseViewHandler(() => new ViewHandlerProvider()).Build();
        using var shell = new MicroSugar.Mxui.Window { Width = 400, Height = 300, StartPosition = StartPosition.CenterScreen };
        var window = (Gtk.Window)shell.Handler!.PlatformView!.View!;
        try
        {
            window.ShowAll();
            // The application/window manager may choose geometry immediately
            // after mapping. Startup callbacks must not replay the old request.
            window.Resize(360, 240); window.Move(80, 100);
            SettleWindow();
            window.GetSize(out var width, out var height); window.GetPosition(out var x, out var y);
            TestContext.WriteLine($"Initial requested=360x240 @80,100; actual={width}x{height} @{x},{y}; DPI={Dpi.FactorOf(window)}");
            // GTK/Win32 may adjust the non-client extents; the original 400x300 DIP request
            // must never replace this smaller, explicitly chosen mapped-window size.
            Assert.IsTrue(Math.Abs(360 - width) < 20); Assert.IsTrue(Math.Abs(240 - height) < 20);
            Assert.AreEqual(80, x); Assert.AreEqual(100, y);
            var first = (width, height, x, y);
            SettleWindow(); window.GetSize(out width, out height); window.GetPosition(out x, out y);
            Assert.AreEqual(first, (width, height, x, y), "Startup idle work changed settled geometry.");
        }
        finally
        {
            window.Destroy();
            typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
        }
    }
    [TestMethod]
    [TestCategory("GtkDisplay")]
    public void ClientSizeTracksNativeResizeWhileDensityReplayIsPending()
    {
        InitializeGtk();
        var previous = MxuiApplication.SharedApplication;
        ApplicationBuilder.UseMxuiApp<ScrollTestApplication>()
            .Use(() => new ApplicationLifeCycle()).UseDispatcher<MxuiDispatcher>()
            .UseViewHandler(() => new ViewHandlerProvider()).Build();
        using var shell = new MicroSugar.Mxui.Window
        { Width = 400, Height = 300, StartPosition = StartPosition.Manual, X = 80, Y = 100 };
        var window = (Gtk.Window)shell.Handler!.PlatformView!.View!;
        var handler = (WindowHandler)shell.Handler;
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var pending = typeof(WindowHandler).GetField("_densityReassertPending", flags)!;
        var scheduled = typeof(WindowHandler).GetField("_densityReassertScheduled", flags)!;
        try
        {
            window.ShowAll(); SettleWindow();
            var before = shell.ClientWidth;
            // Hold the deferred replay pending; the actual client area must
            // still drive both rendering layout and input coordinates now.
            pending.SetValue(handler, true); scheduled.SetValue(handler, true);
            window.Resize(280, 220); SettleWindow();
            window.GetSize(out var width, out var height);
            Assert.AreNotEqual(before, shell.ClientWidth);
            Assert.AreEqual(Dpi.ToDip(width, window), shell.ClientWidth, 1d);
            Assert.AreEqual(Dpi.ToDip(height, window), shell.ClientHeight, 1d);
        }
        finally
        {
            pending.SetValue(handler, false); scheduled.SetValue(handler, false);
            window.Destroy();
            typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
        }
    }

    static void SettleWindow()
    {
        var deadline = System.Diagnostics.Stopwatch.StartNew();
        while (deadline.ElapsedMilliseconds < 400) { Pump(); Thread.Sleep(1); }
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct NativeFrame { public int Left, Top, Right, Bottom; }

    static NativeFrame FrameBounds(Gtk.Window window)
    {
        var hwnd = NativeWindowHandle(window.Window.Handle);
        Assert.AreNotEqual(nint.Zero, hwnd);
        Assert.AreEqual(0, GetFrameAttribute(hwnd, 9, out var bounds, System.Runtime.InteropServices.Marshal.SizeOf<NativeFrame>()));
        return bounds;
    }

    [System.Runtime.InteropServices.DllImport("libgdk-3-0.dll", EntryPoint = "gdk_win32_window_get_handle", CallingConvention = System.Runtime.InteropServices.CallingConvention.Cdecl)]
    static extern nint NativeWindowHandle(nint window);

    [System.Runtime.InteropServices.DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
    static extern int GetFrameAttribute(nint hwnd, int attribute, out NativeFrame bounds, int size);
}
