using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinForms;
using MicroSugar.Mxui.WinForms.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class WinFormsSoftwareApplicationStartupTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod, TestCategory("Win32Display"), TestCategory("Foreground")]
    public void SoftwareGalleryPresentsNavigationAfterLiveThemeChangesWithoutPointerMovement()
    {
        if (Environment.GetEnvironmentVariable("MXUI_RUN_DESKTOP_PRESENTATION_PROBES") != "1")
            Assert.Inconclusive("Opt-in desktop timing probe: run with MXUI_RUN_DESKTOP_PRESENTATION_PROBES=1 on an unobstructed interactive desktop.");
        Exception? threadFailure = null;
        var thread = new Thread(() =>
        {
            var previous = MxuiApplication.SharedApplication;
            var oldMode = Application.ColorMode;
            using var stop = new CancellationTokenSource();
            using var timeout = new System.Windows.Forms.Timer { Interval = 15000 };
            IMxuiApplication? app = null;
            WinFormsRenderSurfaceHost? host = null;
            Control? surface = null;
            Exception? failure = null;
            var frames = 0; var completed = 0; var started = false;
            void Quit() => Application.ExitThread();
            void Post(Action action) => surface!.BeginInvoke(() =>
            {
                if (stop.IsCancellationRequested) return;
                try { action(); } catch (Exception error) { failure = error; Quit(); }
            });
            ThreadExceptionEventHandler unhandled = (_, args) => { failure = args.Exception; Quit(); };
            Application.ThreadException += unhandled;
            timeout.Tick += (_, _) => { failure = new TimeoutException("The gallery failed to present without input."); Quit(); };
            try
            {
                void Step(int index)
                {
                    if (index == 6) { completed = index; Quit(); return; }
                    var shell = (RenderSampleGalleryWindow)app!.MainView;
                    var form = (Form)app.MainView.Handler!.PlatformView!.View!;
                    form.TopMost = true; form.BringToFront();
                    var bounds = new Rectangle(surface!.PointToScreen(System.Drawing.Point.Empty), surface.ClientSize);
                    Assert.IsTrue(surface.ClientSize.Width >= 700 && surface.ClientSize.Height >= 500, "Keep the normal native gallery viewport.");
                    if (!SystemInformation.VirtualScreen.Contains(bounds))
                        Assert.Inconclusive("The interactive desktop cannot contain the normal gallery viewport; do not shrink it for timing.");
                    var beforePath = Path.Combine(TestContext.TestRunResultsDirectory!, $"winforms-step-{index}-before.png");
                    var afterPath = Path.Combine(TestContext.TestRunResultsDirectory!, $"winforms-step-{index}-after.png");
                    var before = DesktopPixels(bounds, beforePath); var beforeFrames = frames;
                    var button = (System.Windows.Forms.Button)(index switch
                    {
                        0 => shell.CategoryNavigation.Children[1],
                        1 => shell.CategoryNavigation.Children[3],
                        2 or 3 => shell.GalleryThemeMode,
                        4 => shell.CategoryNavigation.Children[2],
                        _ => shell.CategoryNavigation.Children[0]
                    }).Handler!.PlatformView!.View!;
                    // Use the native button's click pipeline without moving the
                    // OS pointer into the self-drawn surface to wake its paint.
                    var inputToPixels = System.Diagnostics.Stopwatch.StartNew();
                    button.PerformClick();
                    if (index is 0 or 1 or 4 or 5)
                    {
                        var page = index == 0 ? 1 : index == 1 ? 3 : index == 4 ? 2 : 0;
                        Assert.IsTrue(shell.GalleryTitle.Text!.Contains(RenderSampleGalleryPage.Categories[page]));
                    }
                    else Assert.AreEqual(index == 2 ? ThemeVariant.Light : ThemeVariant.Dark, app.RequestedThemeVariant);
                    TestContext.WriteLine($"Action {index}: {shell.GalleryTitle.Text}; theme={app.RequestedThemeVariant}");
                    _ = Task.Run(async () =>
                    {
                        long after = 0; Exception? error = null;
                        double elapsed = 0;
                        try
                        {
                            do
                            {
                                await Task.Delay(16, stop.Token);
                                after = DesktopPixels(bounds);
                            } while (after == before && inputToPixels.Elapsed < TimeSpan.FromSeconds(3));
                            elapsed = inputToPixels.Elapsed.TotalMilliseconds;
                            DesktopPixels(bounds, afterPath);
                        }
                        catch (OperationCanceledException) { return; }
                        catch (Exception captureError) { error = captureError; }
                        Post(() =>
                        {
                            if (error is not null) throw error;
                            Assert.IsNull(failure, failure?.ToString());
                            Assert.IsTrue(frames > beforeFrames, "A navigation/theme change must schedule drawing.");
                            TestContext.WriteLine($"Step {index}: input-to-first-observed-desktop-pixels={elapsed:F2}ms; frames={frames - beforeFrames}, desktop={before:X}/{after:X}; includes polling/readback overhead.");
                            if (before == after)
                            { TestContext.AddResultFile(beforePath); TestContext.AddResultFile(afterPath); }
                            Assert.AreNotEqual(before, after, "Drawing must change desktop pixels without pointer input.");
                            completed = index + 1; Post(() => Step(index + 1));
                        });
                    });
                }
                app = ApplicationBuilder.UseMxuiApp(() => new RenderSampleApp(enableRasterEffects: true,
                        enableTextEditor: true, renderFailure: error => failure = error))
                    .Use(() => new ApplicationLifeCycle()).UseDispatcher<MxuiDispatcher>()
                    .UseDisplays<DisplayProvider>().UseSystemTheme<SystemThemeProvider>()
                    .UseSystemUiPreferences<SystemUiPreferencesProvider>().UseClipboard<ClipboardPlatform>()
                    .UseExternalOpen<ExternalOpenProvider>().UsePickedFileBookmarks<PickedFileBookmarkProvider>()
                    .UseDragDrop<DragDropProvider>().UseRender().UseViewHandler(() =>
                    {
                        var provider = new ViewHandlerProvider();
                        provider.RegisterRenderSample(() =>
                        {
                            host = new WinFormsRenderSurfaceHost(); surface = (Control)host.PlatformView.View!;
                            host.Frame += (_, _) =>
                            {
                                frames++;
                                if (started) return; started = true;
                                Post(() => { timeout.Start(); Step(0); });
                            };
                            return host;
                        });
                        return provider;
                    }).Build();
                Assert.IsTrue(app.RunAsync().GetAwaiter().GetResult());
                if (failure is AssertInconclusiveException unavailable) throw unavailable;
                Assert.IsNull(failure, failure?.ToString());
                Assert.AreEqual(6, completed);
            }
            catch (Exception error) { threadFailure = error; }
            finally
            {
                stop.Cancel(); timeout.Stop(); Application.ThreadException -= unhandled;
                if (app?.MainView?.Handler?.PlatformView?.View is Form form) form.Dispose();
                Application.SetColorMode(oldMode);
                typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
            }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
        if (threadFailure is not null) ExceptionDispatchInfo.Capture(threadFailure).Throw();
    }

    private static long DesktopPixels(Rectangle bounds, string? path = null)
    {
        using var image = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppRgb);
        try
        {
            using var graphics = Graphics.FromImage(image);
            graphics.CopyFromScreen(bounds.Location, System.Drawing.Point.Empty, bounds.Size);
        }
        catch (System.ComponentModel.Win32Exception error) when (error.NativeErrorCode is 5 or 6)
        {
            Assert.Inconclusive($"Interactive desktop readback is unavailable ({error.NativeErrorCode}); no desktop latency result was collected.");
        }
        if (path is not null) image.Save(path, ImageFormat.Png);
        var data = image.LockBits(new Rectangle(0, 0, image.Width, image.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        try
        {
            var pixels = new byte[checked(data.Stride * data.Height)];
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            for (var i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
            return BitConverter.ToInt64(System.Security.Cryptography.SHA256.HashData(pixels));
        }
        finally { image.UnlockBits(data); }
    }
}
