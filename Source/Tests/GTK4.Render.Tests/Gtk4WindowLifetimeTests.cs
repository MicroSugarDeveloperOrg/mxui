using System.Diagnostics;
using System.Runtime.CompilerServices;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GTK4;
using MicroSugar.Mxui.GTK4.Rendering;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class Gtk4WindowLifetimeTests
{
    [TestMethod, TestCategory("GtkDisplay")]
    [DataRow(false)]
    [DataRow(true)]
    public void NativeCloseReleasesDrawingWindow(bool remount)
    {
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK4 display is required.");
        var previous = MxuiApplication.SharedApplication;
        try
        {
            var app = ApplicationBuilder.UseMxuiApp<RenderSampleApp>()
                .UseRender().UseGTK4().Build();
            app.ExitMode = AppExitMode.Never;
            for (var round = 1; round <= 3; round++)
            {
                var references = OpenAndClose(app, remount);
                var collected = WaitUntil(() => CollectAndCount(references) == 0);
                var retained = references.Where(reference => reference.Target.IsAlive).Select(reference => reference.Name).ToArray();
                Console.WriteLine($"GTK4 remount={remount} round={round}: {retained.Length}/5 retained [{string.Join(", ", retained)}]");
                Assert.IsTrue(collected, $"Round {round}: retained objects: {string.Join(", ", retained)}.");
            }
        }
        finally
        {
            typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
        }
    }

    [TestMethod, TestCategory("GtkDisplay")]
    public void RetainedClosedWindowRejectsShowBeforeAndAfterIdle()
    {
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK4 display is required.");
        var previous = MxuiApplication.SharedApplication;
        try
        {
            var app = ApplicationBuilder.UseMxuiApp<RenderSampleApp>().UseRender().UseGTK4().Build();
            app.ExitMode = AppExitMode.Never;
            using var window = new Window { Width = 400, Height = 240 };
            var native = (Gtk.Window)window.Handler!.PlatformView!.View!;
            var cancel = true;
            window.Closing += (_, args) => args.Cancel = cancel;
            Exception? callbackError = null;
            var registeredInCallback = false;
            var closedCalls = 0;
            window.Closed += (_, _) =>
            {
                closedCalls++;
                try { window.Show(); }
                catch (Exception error) { callbackError = error; }
                registeredInCallback = app.Windows.All.Contains(window);
            };

            window.Show();
            Assert.IsTrue(WaitUntil(native.GetMapped));
            native.Close();
            window.Hide();
            window.Show();
            Assert.IsTrue(WaitUntil(native.GetMapped));
            Assert.AreEqual(0, closedCalls);
            Assert.IsTrue(app.Windows.All.Contains(window));

            cancel = false;
            native.Close();
            Exception? beforeIdle = null;
            try { window.Show(); }
            catch (Exception error) { beforeIdle = error; }
            var registeredBeforeIdle = app.Windows.All.Contains(window);
            Assert.IsTrue(WaitUntil(() => window.Handler is null));
            Exception? afterIdle = null;
            try { window.Show(); }
            catch (Exception error) { afterIdle = error; }
            var registeredAfterIdle = app.Windows.All.Contains(window);
            Console.WriteLine($"Show after close: callback={callbackError?.GetType().Name}/{registeredInCallback}, before idle={beforeIdle?.GetType().Name}/{registeredBeforeIdle}, after idle={afterIdle?.GetType().Name}/{registeredAfterIdle}");
            Assert.AreEqual(1, closedCalls);
            Assert.IsInstanceOfType<InvalidOperationException>(callbackError);
            Assert.IsInstanceOfType<InvalidOperationException>(beforeIdle);
            Assert.IsInstanceOfType<InvalidOperationException>(afterIdle);
            Assert.IsFalse(registeredInCallback || registeredBeforeIdle || registeredAfterIdle);
        }
        finally
        {
            typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
        }
    }

    [TestMethod, TestCategory("GtkDisplay")]
    public void ReconnectingTheSameNativeWindowReplacesOnlyItsRetiredSubscriptions()
    {
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK4 display is required.");
        var previous = MxuiApplication.SharedApplication;
        try
        {
            var app = ApplicationBuilder.UseMxuiApp<RenderSampleApp>().UseRender().UseGTK4().Build();
            app.ExitMode = AppExitMode.Never;
            using var native = Gtk.Window.New();
            using var first = new Window();
            using var second = new Window();
            first.Handler!.DisconnectHandler();
            second.Handler!.DisconnectHandler();

            var retired = new BorrowedWindowHandler(native);
            retired.SetVirtualView(first);
            var retiredClosings = 0;
            var retiredReleases = 0;
            first.Closing += (_, _) => retiredClosings++;
            WindowHandler.TrackRenderSurface(native, _ => retiredReleases++);
            ((IViewHandler)retired).DisconnectHandler();

            var current = new BorrowedWindowHandler(native);
            current.SetVirtualView(second);
            current.Reconnect(second);
            var currentClosings = 0;
            var currentReleases = 0;
            second.Closing += (_, _) => currentClosings++;
            WindowHandler.TrackRenderSurface(native, _ => currentReleases++);
            second.Show();
            Assert.IsTrue(WaitUntil(native.GetMapped));
            native.Close();
            Assert.IsTrue(WaitUntil(() => second.Handler is null));
            Assert.AreEqual(0, retiredClosings);
            Assert.AreEqual(0, retiredReleases);
            Assert.AreEqual(1, currentClosings);
            Assert.AreEqual(1, currentReleases);
        }
        finally
        {
            typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
        }
    }

    private sealed class BorrowedWindowHandler(Gtk.Window window) : WindowHandler
    {
        protected override PlatformView<Gtk.Window> CreatePlatformElement()
            => new(window, window.Handle.DangerousGetHandle(), () => { });

        internal void Reconnect(IWindow view) => ConnectHandler(view, (PlatformView<Gtk.Window>)((IViewHandler)this).PlatformView!);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (string Name, WeakReference Target)[] OpenAndClose(IMxuiApplication app, bool remount)
    {
        var text = new DrawingTextBlock { Text = "GTK4 window lifetime" };
        var scene = new DrawingScene(app) { Content = text };
        var view = new DrawingContentView(scene);
        var window = new Window { Width = 630, Height = 240, Content = view };
        var native = (Gtk.Window)window.Handler!.PlatformView!.View!;
        var closed = false;
        var cancel = true;
        window.Closing += (_, args) => args.Cancel = cancel;
        window.Closed += (_, _) => closed = true;
        try
        {
            window.Show();
            Assert.IsTrue(WaitUntil(() => native.GetMapped() && scene.SurfaceInfo is { PixelWidth: > 0, PixelHeight: > 0 }));
            native.Close();
            Pump();
            Assert.IsFalse(closed);
            Assert.IsTrue(native.GetMapped(), "Cancelling the close keeps the window mapped.");

            if (remount)
            {
                var drawingWidget = (Gtk.Widget)view.Handler!.PlatformView!.View!;
                window.Content = null;
                Assert.IsTrue(WaitUntil(() => !drawingWidget.GetMapped()));
                window.Content = view;
                window.Width = 710;
                Assert.IsTrue(WaitUntil(() => drawingWidget.GetMapped() && scene.SurfaceInfo is { LogicalSize.Width: >= 700 }),
                    "The same drawing view must render at the new width after remount.");
            }
        }
        finally
        {
            cancel = false;
            native.Close();
            Pump();
        }

        Assert.IsTrue(closed);
        Assert.IsFalse(app.Windows.All.Contains(window));
        return
        [
            ("window", new(window)), ("native window", new(native)), ("view", new(view)),
            ("scene", new(scene)), ("text", new(text))
        ];
    }

    private static bool WaitUntil(Func<bool> condition)
    {
        var timeout = Stopwatch.StartNew();
        do
        {
            Pump();
            if (condition()) return true;
            Thread.Sleep(15);
        } while (timeout.ElapsedMilliseconds < 5000);
        return false;
    }

    private static void Pump()
    {
        var context = GLib.MainContext.Default();
        for (var i = 0; i < 100 && context.Pending(); i++) context.Iteration(false);
    }

    private static int CollectAndCount((string Name, WeakReference Target)[] references)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        return references.Count(reference => reference.Target.IsAlive);
    }
}
