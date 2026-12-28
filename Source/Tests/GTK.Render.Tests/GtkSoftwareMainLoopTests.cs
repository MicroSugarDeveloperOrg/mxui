using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GTK;
using MicroSugar.Mxui.GTK.Rendering;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;
using System.Diagnostics;
using System.Reflection;

namespace MicroSugar.Mxui.ContractTests;

public partial class GtkGpuInteractionTests
{
    [TestMethod, TestCategory("GtkDisplay")]
    public void SoftwareButtonPresentsOnTheBlockingGtkMainLoop()
    {
        if (!OperatingSystem.IsWindows()) Assert.Inconclusive("This probe verifies the GTK3 Win32 software presentation boundary.");
        InitializeToolkit();
        var previous = MxuiApplication.SharedApplication;
        var lifecycle = new ApplicationLifeCycle();
        GtkRenderSurfaceHost? host = null;
        Exception? failure = null;
        var app = ApplicationBuilder.UseMxuiApp(() => new RenderSampleApp(enableRasterEffects: true, enableTextEditor: true))
            .Use(() => lifecycle).UseDispatcher<MxuiDispatcher>().UseDisplays<DisplayProvider>()
            .UseSystemTheme<SystemThemeProvider>().UseSystemUiPreferences<SystemUiPreferencesProvider>()
            .UseTestRenderHost(() => host = new GtkRenderSurfaceHost())
            .UseViewHandler(() => new ViewHandlerProvider()).Build();
        app.RequestedThemeVariant = ThemeVariant.Light;
        ((IApplicationLifeCycle)lifecycle).OnStarting().GetAwaiter().GetResult();
        using var shell = new RenderSampleGalleryWindow(failure: error => failure = error)
            { StartPosition = StartPosition.Manual, X = 80, Y = 100 };
        var window = (Gtk.Window)shell.Handler!.PlatformView!.View!;
        var frames = 0; host!.Frame += (_, _) => frames++;
        var stage = 0; var before = 0; var clicks = 0;
        long beforePixels = 0;
        var clock = Stopwatch.StartNew(); var started = TimeSpan.Zero;
        using var diagnostics = RenderPerformanceDiagnostics.Subscribe(sample =>
        {
            if (sample.Stage.StartsWith("Gtk.Software", StringComparison.Ordinal))
                TestContext.WriteLine($"{sample.Stage}: {sample.Elapsed.TotalMilliseconds:F1}ms");
        });
        var sourceFinished = false;
        uint source = GLib.Timeout.Add(12000, () =>
        { sourceFinished = true; Gtk.Application.Quit(); return false; });
        void Post(Action action) => GLib.Idle.Add(() =>
        {
            try
            {
                action();
            }
            catch (Exception error) { failure = error; Gtk.Application.Quit(); }
            return false;
        });
        void Presented(object? sender, EventArgs args)
        {
            if (stage == 0)
            {
                stage = -1;
                Post(() =>
                {
                    beforePixels = SoftwarePixels("gtk-before.png"); before = frames; started = clock.Elapsed; stage = 1; ClickNavigation(shell, 1);
                    TestContext.WriteLine($"Navigation title={shell.GalleryTitle.Text}, selected={typeof(RenderSampleGalleryWindow).GetField("_selected", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(shell)}");
                });
            }
            else if (stage == 1 && frames > before)
            {
                // A queued expose may still publish a frame drawn before the
                // navigation completed. Wait for changed pixels, never force
                // another paint or wake the loop with a periodic timer.
                if (SoftwarePixels("gtk-after.png") == beforePixels) return;
                stage = -1;
                Post(() =>
                {
                    TestContext.WriteLine($"Main-loop page present: {(clock.Elapsed - started).TotalMilliseconds:F1}ms");
                    Assert.IsTrue(clock.Elapsed - started < TimeSpan.FromSeconds(2));
                    Assert.AreNotEqual(beforePixels, SoftwarePixels("gtk-after.png"), "The completed native presentation must contain the newly selected page.");
                    var scene = (DrawingScene)typeof(RenderSampleGalleryWindow).GetField("_scene", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(shell)!;
                    var point = FindButtonPoint(scene);
                    var button = FindButton(scene.HitTest(point))!;
                    button.Click += (_, _) => clicks++;
                    beforePixels = SoftwarePixels("gtk-before-click.png");
                    before = frames; started = clock.Elapsed; stage = 2; NativePointerClick(host, window, point);
                });
            }
            else if (stage == 2 && frames > before)
            {
                if (SoftwarePixels("gtk-after-click.png") == beforePixels) return;
                stage = -1;
                Post(() =>
                {
                    TestContext.WriteLine($"Main-loop click present: {(clock.Elapsed - started).TotalMilliseconds:F1}ms");
                    Assert.IsTrue(clock.Elapsed - started < TimeSpan.FromSeconds(2));
                    Assert.AreNotEqual(beforePixels, SoftwarePixels("gtk-after-click.png"), "The clicked state must reach native pixels, not just a drawing callback.");
                    beforePixels = SoftwarePixels("gtk-before-theme.png"); before = frames;
                    started = clock.Elapsed; stage = 3; app.RequestedThemeVariant = ThemeVariant.Dark;
                });
            }
            else if (stage is >= 3 and <= 6 && frames > before)
            {
                if (SoftwarePixels($"gtk-theme-stage-{stage}.png") == beforePixels) return;
                var completed = stage; stage = -1;
                Post(() =>
                {
                    TestContext.WriteLine($"Theme/navigation stage {completed}: {(clock.Elapsed - started).TotalMilliseconds:F1}ms");
                    Assert.IsTrue(clock.Elapsed - started < TimeSpan.FromSeconds(2));
                    if (completed == 6) { stage = 7; Gtk.Application.Quit(); return; }
                    beforePixels = SoftwarePixels($"gtk-before-stage-{completed + 1}.png"); before = frames;
                    started = clock.Elapsed; stage = completed + 1;
                    if (completed == 3) ClickNavigation(shell, 2);
                    else if (completed == 4) app.RequestedThemeVariant = ThemeVariant.Light;
                    else ClickNavigation(shell, 1);
                });
            }
        }
        long SoftwarePixels(string file)
        {
            var area = (Gtk.Widget)host.PlatformView.View!;
            var owner = area;
            while (!owner.HasWindow && owner.Parent is { } parent) owner = parent;
            Assert.IsTrue(area.TranslateCoordinates(owner, 0, 0, out var originX, out var originY));
            using var pixels = new Gdk.Pixbuf(Capture(area.Window.Handle, originX, originY, area.AllocatedWidth, area.AllocatedHeight));
            pixels.Save(Path.Combine(TestContext.ResultsDirectory!, file), "png");
            long hash = 17;
            for (var y = 0; y < pixels.Height; y += 4)
                for (var x = 0; x < pixels.Width * pixels.NChannels; x += 4)
                    hash = unchecked(hash * 31 + System.Runtime.InteropServices.Marshal.ReadByte(pixels.Pixels, y * pixels.Rowstride + x));
            return hash;
        }
        host.NativeSubmissionFlushed += Presented;
        try
        {
            ShowWindow(window);
            Gtk.Application.Run(); // Do not replace the real frame-clock loop with RunIteration polling.
            Assert.IsNull(failure, failure?.ToString());
            Assert.AreEqual(7, stage, "Software draw, theme switching and subsequent navigation must run on the native main loop, without resizing or manually pumping.");
            Assert.AreEqual(1, clicks);
            Assert.IsTrue(host.NativeSubmissionCount >= 3);
        }
        finally
        {
            host.NativeSubmissionFlushed -= Presented;
            if (!sourceFinished) GLib.Source.Remove(source);
            HideWindow(window); window.Destroy(); shell.Dispose();
            Assert.IsFalse(host.HasPendingNativePresentation);
            ((IApplicationLifeCycle)lifecycle).OnStopped().GetAwaiter().GetResult();
            typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
        }
    }
}
