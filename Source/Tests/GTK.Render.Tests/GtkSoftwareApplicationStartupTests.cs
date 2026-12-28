using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.GTK;
using MicroSugar.Mxui.GTK.Rendering;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

public partial class GtkGpuInteractionTests
{
    [TestMethod, TestCategory("GtkDisplay")]
    public void SoftwareGalleryUsesFullApplicationStartupAndChangesDesktopPixels()
    {
        if (!OperatingSystem.IsWindows()) Assert.Inconclusive("Win32 desktop presentation probe.");
        if (Environment.GetEnvironmentVariable("MXUI_RUN_DESKTOP_PRESENTATION_PROBES") != "1")
            Assert.Inconclusive("Opt-in desktop timing probe: run with MXUI_RUN_DESKTOP_PRESENTATION_PROBES=1 on an unobstructed interactive desktop.");
        var previous = MxuiApplication.SharedApplication;
        using var stop = new CancellationTokenSource();
        IMxuiApplication? app = null;
        GtkRenderSurfaceHost? host = null;
        RenderSampleGalleryWindow? shell = null;
        Exception? failure = null;
        var frames = 0; var completed = 0; var started = false;
        var oldSink = RenderPerformanceDiagnostics.Sink;
        RenderPerformanceDiagnostics.Sink = static (_, _, _) => { };
        using var diagnostics = RenderPerformanceDiagnostics.Subscribe(sample =>
        {
            if (sample.Stage.StartsWith("Surface.") || sample.Stage is "Gtk.Software.Draw" or "Gtk.Software.WaitForDraw" or
                "Gtk.Software.FrameQueued" or "Gtk.Software.PresentFlush" or "Sample.Create")
                TestContext.WriteLine($"{sample.Stage}: {sample.Elapsed.TotalMilliseconds:F1}ms; {sample.Subject}");
        });
        uint timeout = 0; var timedOut = false;
        void Post(Action action) => GLib.Idle.Add(() =>
        {
            if (stop.IsCancellationRequested) return false;
            try { action(); } catch (Exception error) { failure = error; Gtk.Application.Quit(); }
            return false;
        });
        void Step(int index)
        {
            shell ??= (RenderSampleGalleryWindow)app!.MainView;
            if (index == 6) { completed = index; Gtk.Application.Quit(); return; }
            var widget = (Gtk.Widget)host!.PlatformView.View!;
            var beforePath = Path.Combine(TestContext.TestRunResultsDirectory!, $"gtk-step-{index}-before.png");
            var afterPath = Path.Combine(TestContext.TestRunResultsDirectory!, $"gtk-step-{index}-after.png");
            var before = DesktopPixels(ReadDesktopBounds(widget), beforePath); var beforeFrames = frames;
            var clock = Stopwatch.StartNew();
            var nativeButton = (Gtk.Button)(index switch
            {
                0 => shell.CategoryNavigation.Children[1],
                1 => shell.CategoryNavigation.Children[3],
                2 or 3 => shell.GalleryThemeMode,
                4 => shell.CategoryNavigation.Children[2],
                _ => shell.CategoryNavigation.Children[0]
            }).Handler!.PlatformView!.View!;
            ClickNativeButtonPointer(nativeButton);
            if (index is 0 or 1 or 4 or 5)
            {
                var page = index == 0 ? 1 : index == 1 ? 3 : index == 4 ? 2 : 0;
                Assert.IsTrue(shell.GalleryTitle.Text!.Contains(RenderSampleGalleryPage.Categories[page]), "The native pointer must select the intended page.");
            }
            TestContext.WriteLine($"Action {index}: title={shell.GalleryTitle.Text}; theme={app!.RequestedThemeVariant}");
            var desktopBounds = ReadDesktopBounds(widget);
            // Observe from a worker before posting back to GTK. A GTK timeout
            // or GDK window read must not wake/flush the surface being checked.
            _ = Task.Run(async () =>
            {
                try { await Task.Delay(800, stop.Token); }
                catch (OperationCanceledException) { return; }
                long after = 0; Exception? captureError = null;
                try { after = DesktopPixels(desktopBounds, afterPath); }
                catch (Exception error) { captureError = error; }
                Post(() =>
                {
                    if (captureError is not null) throw captureError;
                    Assert.IsNull(failure, failure?.ToString());
                    Assert.IsTrue(frames > beforeFrames, $"Step {index} must draw a new frame.");
                    TestContext.WriteLine($"Full startup step {index}: {clock.ElapsedMilliseconds}ms; frames={frames - beforeFrames}; desktop={before:X}/{after:X}");
                    if (before == after)
                    {
                        TestContext.AddResultFile(beforePath); TestContext.AddResultFile(afterPath);
                    }
                    Assert.AreNotEqual(before, after, $"Step {index}: newly drawn pixels must reach the desktop without GDK readback.");
                    completed = index + 1; Post(() => Step(index + 1));
                });
            });
        }
        app = ApplicationBuilder.UseMxuiApp(() => new RenderSampleApp(enableRasterEffects: true, enableTextEditor: true,
                renderFailure: error => failure = error))
            .Use(() => new ApplicationLifeCycle()).UseDispatcher<MxuiDispatcher>()
            .UseDisplays<DisplayProvider>().UseSystemTheme<SystemThemeProvider>()
            .UseSystemUiPreferences<SystemUiPreferencesProvider>().UseClipboard<GtkClipboardPlatform>()
            .UseExternalOpen<ExternalOpenProvider>().UsePickedFileBookmarks<PickedFileBookmarkProvider>()
            .UseDragDrop<DragDropProvider>()
            .UseViewHandler(() => new ViewHandlerProvider())
            .UseTestRenderHost(() =>
                {
                    host = new GtkRenderSurfaceHost(); host.Frame += (_, _) => frames++;
                    host.StateChanged += (_, _) => TestContext.WriteLine($"Host available={host.IsAvailable}, visible={host.IsVisible}; info={host.Info.LogicalSize.Width}x{host.Info.LogicalSize.Height}");
                    host.NativeSubmissionFlushed += (_, _) =>
                    {
                        if (started) return; started = true;
                        Post(() => Step(0));
                    };
                    timeout = GLib.Timeout.Add(15000, () =>
                    { timedOut = true; Gtk.Application.Quit(); return false; });
                    return host;
                })
            .Build();
        try
        {
            Assert.IsTrue(app.RunAsync().GetAwaiter().GetResult());
            TestContext.WriteLine($"Run returned: frames={frames}, started={started}, timeout={timedOut}");
            Assert.IsNull(failure, failure?.ToString());
            Assert.AreEqual(6, completed, "The real RunAsync startup must support navigation and live theme changes.");
        }
        finally
        {
            stop.Cancel();
            RenderPerformanceDiagnostics.Sink = oldSink;
            if (timeout != 0 && !timedOut) GLib.Source.Remove(timeout);
            if (app.MainView?.Handler?.PlatformView?.View is Gtk.Window window) window.Destroy();
            typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
        }
    }

    private static DesktopRect ReadDesktopBounds(Gtk.Widget widget)
    {
        var window = DesktopWindowHandle(widget.Window.Handle);
        Assert.IsTrue(DesktopWindowBounds(window, out var bounds));
        return bounds;
    }
    private static long DesktopPixels(DesktopRect bounds, string? path = null)
    {
        var width = bounds.Right - bounds.Left; var height = bounds.Bottom - bounds.Top;
        Assert.IsTrue(width > 0 && height > 0, "The observed surface must have a visible desktop rectangle.");
        var dc = DesktopGetDC(0); Assert.AreNotEqual(nint.Zero, dc);
        nint memory = 0, bitmap = 0, old = 0;
        try
        {
            memory = DesktopCreateDC(dc); Assert.AreNotEqual(nint.Zero, memory);
            bitmap = DesktopCreateBitmap(dc, width, height); Assert.AreNotEqual(nint.Zero, bitmap);
            old = DesktopSelectObject(memory, bitmap);
            Assert.IsTrue(old != nint.Zero && old != new nint(-1));
            Assert.IsTrue(DesktopCopy(memory, 0, 0, width, height, dc, bounds.Left, bounds.Top, 0x00CC0020));
            DesktopSelectObject(memory, old); // GetDIBits requires an unselected bitmap.
            var pixels = new byte[checked(width * height * 4)];
            var header = new DesktopBitmapHeader { Size = 40, Width = width, Height = -height, Planes = 1, Bits = 32 };
            Assert.AreEqual(height, DesktopReadBitmap(memory, bitmap, 0, (uint)height, pixels, ref header, 0));
            // BI_RGB's fourth byte is unspecified; compare every actual RGB
            // pixel rather than sparse points that can miss new text entirely.
            for (var i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
            if (path is not null)
            {
                var rgba = (byte[])pixels.Clone();
                for (var i = 0; i < rgba.Length; i += 4)
                    (rgba[i], rgba[i + 2]) = (rgba[i + 2], rgba[i]);
                File.WriteAllBytes(path, DrawingImage.FromRgba32(width, height, rgba).EncodePng());
            }
            return BitConverter.ToInt64(System.Security.Cryptography.SHA256.HashData(pixels));
        }
        finally
        {
            if (old != nint.Zero && old != new nint(-1)) DesktopSelectObject(memory, old);
            if (bitmap != nint.Zero) DesktopDeleteObject(bitmap);
            if (memory != nint.Zero) DesktopDeleteDC(memory);
            DesktopReleaseDC(0, dc);
        }
    }
    private static void ClickNativeButtonPointer(Gtk.Button button)
    {
        var input = new Gdk.Window(ButtonEventWindow(button.Handle));
        var template = (Gdk.EventButton)Gdk.EventHelper.New(Gdk.EventType.ButtonPress);
        template.Window = input;
        var pointer = (Gdk.EventButton)Gdk.EventHelper.Copy(template);
        template.Window = null; Gdk.EventHelper.Free(template);
        try
        {
            SetDevice(pointer.Handle, Gdk.Display.Default.DefaultSeat.Pointer.Handle);
            pointer.Button = 1; pointer.X = button.AllocatedWidth / 2d; pointer.Y = button.AllocatedHeight / 2d;
            MainDoEvent(pointer.Handle);
            pointer.Type = Gdk.EventType.ButtonRelease; MainDoEvent(pointer.Handle);
        }
        finally { Gdk.EventHelper.Free(pointer); }
    }
    [DllImport("libgtk-3-0.dll", EntryPoint = "gtk_button_get_event_window", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint ButtonEventWindow(nint button);
    [StructLayout(LayoutKind.Sequential)]
    private struct DesktopRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll", EntryPoint = "GetWindowRect")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DesktopWindowBounds(nint window, out DesktopRect bounds);
    [DllImport("user32.dll", EntryPoint = "GetDC")]
    private static extern nint DesktopGetDC(nint window);
    [DllImport("user32.dll", EntryPoint = "ReleaseDC")]
    private static extern int DesktopReleaseDC(nint window, nint dc);
    [StructLayout(LayoutKind.Sequential)]
    private struct DesktopBitmapHeader
    {
        public uint Size; public int Width, Height; public ushort Planes, Bits;
        public uint Compression, ImageSize; public int XResolution, YResolution; public uint Colors, ImportantColors;
    }
    [DllImport("gdi32.dll", EntryPoint = "GetDIBits")]
    private static extern int DesktopReadBitmap(nint dc, nint bitmap, uint start, uint count,
        [Out] byte[] pixels, ref DesktopBitmapHeader header, uint usage);
    [DllImport("gdi32.dll", EntryPoint = "CreateCompatibleDC")]
    private static extern nint DesktopCreateDC(nint dc);
    [DllImport("gdi32.dll", EntryPoint = "CreateCompatibleBitmap")]
    private static extern nint DesktopCreateBitmap(nint dc, int width, int height);
    [DllImport("gdi32.dll", EntryPoint = "SelectObject")]
    private static extern nint DesktopSelectObject(nint dc, nint item);
    [DllImport("gdi32.dll", EntryPoint = "DeleteObject")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DesktopDeleteObject(nint item);
    [DllImport("gdi32.dll", EntryPoint = "DeleteDC")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DesktopDeleteDC(nint dc);
    [DllImport("gdi32.dll", EntryPoint = "BitBlt")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DesktopCopy(nint target, int x, int y, int width, int height, nint source, int sx, int sy, uint operation);
}
