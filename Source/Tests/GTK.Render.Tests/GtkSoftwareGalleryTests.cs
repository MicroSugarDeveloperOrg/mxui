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
    public void SoftwareHostQueuesFractionalDamageInWidgetCoordinates()
    {
        InitializeToolkit();
        using var window = new Gtk.Window { Title = "Partial Cairo expose" };
        using var host = new GtkRenderSurfaceHost();
        using var layout = new Gtk.Fixed();
        window.Add(layout);
        host.SetFrame(new Rect(0, 0, 200, 140));
        layout.Put((Gtk.Widget)host.PlatformView.View!, 31, 27);
        try
        {
            ShowWindow(window); Settle();
            var clips = new List<Rect>();
            host.Exposed += (_, e) => { if (e.Bounds is Rect clip) clips.Add(clip); };
            var ink = new Rect(17.25, 11.5, 38.5, 23.25);
            host.SetDamage(ink); host.RequestFrame(); Settle();
            Assert.IsTrue(clips.Any(clip => clip.Left <= ink.Left && clip.Top <= ink.Top &&
                clip.Right >= ink.Right && clip.Bottom >= ink.Bottom &&
                clip.Width <= ink.Width + 3 && clip.Height <= ink.Height + 3),
                $"Expected the outward-rounded local ink, received {string.Join(", ", clips)}");
        }
        finally { HideWindow(window); window.Destroy(); }
    }

    [TestMethod, TestCategory("GtkDisplay")]
    public void SoftwareGalleryPresentsEveryPageAndContinuesAfterNavigation()
    {
        InitializeToolkit();
        var previous = MxuiApplication.SharedApplication;
        var previousSink = RenderPerformanceDiagnostics.Sink;
        var lifecycle = new ApplicationLifeCycle();
        var previousDarkPreference = Gtk.Settings.Default.ApplicationPreferDarkTheme;
        IRenderSurfaceHost? host = null;
        Exception? failure = null;
        var samples = new List<RenderPerformanceSample>();
        using var diagnostics = RenderPerformanceDiagnostics.Subscribe(samples.Add);
        ApplicationBuilder.UseMxuiApp(() => new RenderSampleApp(enableRasterEffects: true, enableTextEditor: true))
            .UseGTK().Use(() => lifecycle)
            .UseTestRenderHost(() => host = new GtkRenderSurfaceHost())
            .Build();
        ((IApplicationLifeCycle)lifecycle).OnStarting().GetAwaiter().GetResult();
        using var shell = new RenderSampleGalleryWindow(failure: error => failure = error)
            { StartPosition = StartPosition.Manual, X = 80, Y = 100 };
        var window = (Gtk.Window)shell.Handler!.PlatformView!.View!;
        var frames = 0; host!.Frame += (_, _) => frames++;
        try
        {
            ShowWindow(window); Settle();
            for (var index = 1; index < RenderSampleGalleryPage.Categories.Length; index++)
            {
                samples.Clear(); var before = frames; var time = Stopwatch.StartNew();
                ClickNavigation(shell, index);
                var navigation = time.Elapsed.TotalMilliseconds;
                while (frames == before && failure is null && time.ElapsedMilliseconds < 5000)
                { Pump(); Thread.Sleep(1); }
                TestContext.WriteLine($"{index}: {RenderSampleGalleryPage.Categories[index]}; navigation={navigation:F1}ms, presented={time.Elapsed.TotalMilliseconds:F1}ms, frames={frames - before}");
                foreach (var sample in samples.Where(s => s.Stage.StartsWith("Sample.Page", StringComparison.Ordinal)))
                    TestContext.WriteLine($"  {sample.Stage}: {sample.Elapsed.TotalMilliseconds:F1}ms");
                Assert.IsNull(failure, failure?.ToString());
                Assert.IsTrue(frames > before, "Every selected page must be presented without a resize.");
                Assert.IsTrue(shell.GalleryTitle.Text!.Contains(RenderSampleGalleryPage.Categories[index], StringComparison.Ordinal), $"Expected {RenderSampleGalleryPage.Categories[index]}, actual {shell.GalleryTitle.Text}.");
            }
            ClickNavigation(shell, 1); Settle();
            var page = (RenderSampleGalleryPage)typeof(RenderSampleGalleryWindow).GetField("_page", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(shell)!;
            var scene = (DrawingScene)typeof(RenderSampleGalleryWindow).GetField("_scene", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(shell)!;
            var point = FindButtonPoint(scene);
            var button = FindButton(scene.HitTest(point))!;
            var clicks = 0; button.Click += (_, _) => clicks++;
            var beforePixels = Snapshot(host, window);
            for (var index = 1; index <= 10; index++)
            {
                var before = frames; var time = Stopwatch.StartNew();
                NativePointerClick(host, window, point);
                var input = time.Elapsed.TotalMilliseconds;
                while (frames == before && failure is null && time.ElapsedMilliseconds < 5000)
                { Pump(); Thread.Sleep(1); }
                Assert.AreEqual(index, clicks, "Native GTK pointer events must reach the drawing button.");
                Assert.IsTrue(frames > before, "Click feedback must reach a new software frame without resizing.");
                Assert.IsTrue(time.ElapsedMilliseconds < 5000, "Input/repaint must not stall for a minute.");
                TestContext.WriteLine($"Button click {index}: input={input:F1}ms, presented={time.Elapsed.TotalMilliseconds:F1}ms");
            }
            if (OperatingSystem.IsWindows()) Assert.AreNotEqual(beforePixels, Snapshot(host, window), "Changed text must reach actual native pixels.");
            var themeButton = (Gtk.Button)shell.GalleryThemeMode.Handler!.PlatformView!.View!;
            // The gallery button toggles between the light and dark variants from the actual theme.
            var startsDark = Equals(MxuiApplication.SharedApplication!.ActualThemeVariant, ThemeVariant.Dark);
            themeButton.Click(); Settle();
            Assert.AreEqual(startsDark ? ThemeVariant.Light : ThemeVariant.Dark, MxuiApplication.SharedApplication.RequestedThemeVariant);
            Assert.AreEqual(!startsDark, Gtk.Settings.Default.ApplicationPreferDarkTheme);
            var toggledPixels = Snapshot(host, window);
            themeButton.Click(); Settle();
            Assert.AreEqual(startsDark ? ThemeVariant.Dark : ThemeVariant.Light, MxuiApplication.SharedApplication.RequestedThemeVariant);
            Assert.AreEqual(startsDark, Gtk.Settings.Default.ApplicationPreferDarkTheme);
            if (OperatingSystem.IsWindows()) Assert.AreNotEqual(toggledPixels, Snapshot(host, window), "The same software host must present live light/dark Ant Design colors.");
            Assert.IsNull(failure, failure?.ToString());
        }
        finally
        {
            HideWindow(window); window.Destroy();
            try { shell.Dispose(); }
            finally
            {
                RenderPerformanceDiagnostics.Sink = previousSink;
                ((IApplicationLifeCycle)lifecycle).OnStopped().GetAwaiter().GetResult();
                Gtk.Settings.Default.ApplicationPreferDarkTheme = previousDarkPreference;
                typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
            }
        }
    }
}
