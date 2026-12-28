using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GTK;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.GTK.Rendering;
using MicroSugar.Mxui.GTK.Rendering.OpenGL;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public partial class GtkCloseResourceTests
{
    [TestMethod, TestCategory("GtkDisplay")]
    [DataRow(false)]
    [DataRow(true)]
    public void DrawingWindowIsCollectedAfterNativeClose(bool remount)
    {
        Gtk3DpiInterop.TryEnablePerMonitorAwareness();
        try { Gtk.Application.Init(); }
        catch (DllNotFoundException e) { Assert.Inconclusive("GTK3 native runtime required: " + e.Message); }

        var previous = MxuiApplication.SharedApplication;
        try
        {
            var app = ApplicationBuilder.UseMxuiApp(() => new RenderSampleApp())
                .UseRender().UseGTK().Build();
            app.ExitMode = AppExitMode.Never;
            for (var round = 1; round <= 3; round++)
            {
                var targets = ShowAndClose(app, remount);
                for (var pass = 0; pass < 8 && targets.Any(target => target.IsAlive); pass++)
                {
                    Drain();
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
                    GC.WaitForPendingFinalizers();
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
                }

                var retained = targets.Where(target => target.IsAlive).Select(target => target.Name).ToArray();
                Console.WriteLine($"GTK3 remount={remount} round={round}: {retained.Length}/5 retained [{string.Join(", ", retained)}]");
                Assert.AreEqual(0, retained.Length, $"Round {round}: objects remained after native close.");
            }
        }
        finally { typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous); }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ObservedObject[] ShowAndClose(IMxuiApplication app, bool remount)
    {
        var label = new DrawingTextBlock { Text = "Native GTK window collection", Theme = null };
        var scene = new DrawingScene(app) { Content = label };
        var view = new DrawingContentView(scene);
        var window = new Window { Title = "GTK lifecycle regression", Width = 530, Height = 225, Content = view };
        Assert.IsNull(window.Owner);
        var native = (Gtk.Window)window.Handler!.PlatformView!.View!;
        var area = ((Gtk.Overlay)view.Handler!.PlatformView!.View!).Child;
        var host = (IRenderSurfaceHost)view.Handler.GetType()
            .GetField("_host", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(view.Handler)!;
        var closed = false;
        window.Closed += (sender, _) => closed = sender is Window model && !app.Windows.All.Contains(model);
        window.Show();
        try
        {
            Assert.IsTrue(WaitFor(() => native.IsMapped && area.IsMapped && scene.SurfaceInfo is { PixelWidth: > 0 }
                && host.Surface.GetFeature<IRenderSurfaceTextLayoutFeature>() is not null),
                "The first frame must create a text measurement context before close or removal.");
            if (remount)
            {
                var initialWidth = scene.SurfaceInfo!.LogicalSize.Width;
                window.Content = null;
                Drain();
                Assert.IsFalse(area.IsRealized, "Removing the view must unrealize its native drawing area.");
                Assert.IsNull(host.Surface.GetFeature<IRenderSurfaceTextLayoutFeature>());
                window.Content = view;
                window.Width = 610;
                var widened = WaitFor(() => area.IsMapped && scene.SurfaceInfo?.LogicalSize.Width > initialWidth + 40);
                Assert.AreSame(area, ((Gtk.Overlay)view.Handler!.PlatformView!.View!).Child);
                native.GetSize(out var width, out _);
                Console.WriteLine($"GTK3 remount geometry: requested={window.Width} DIP, native client={width}, native allocation={native.AllocatedWidth}, " +
                    $"area allocation={area.AllocatedWidth}, logical to GTK scale={GtkViewLayout.GetLogicalToGtkScale(area)}, " +
                    $"viewport={initialWidth}->{scene.SurfaceInfo?.LogicalSize.Width} DIP ({scene.SurfaceInfo?.PixelWidth} device px)");
                Assert.IsTrue(widened, "The remounted drawing area must render at the wider client size.");
            }
            Assert.IsNull(view.LastRenderError);
        }
        finally
        {
            window.OnGotFocus(EventArgs.Empty);
            native.Close();
            Drain();
        }
        Assert.IsTrue(closed, "The native Close must remove the ordinary window from the application.");
        Assert.IsNull(window.FocusedView, "Closing must release any remaining focus in this window.");
        Assert.IsNull(host.Surface.GetFeature<IRenderSurfaceTextLayoutFeature>());

        return new ObservedObject[]
        {
            new("window", new(window)), new("native", new(native)), new("view", new(view)),
            new("scene", new(scene)), new("label", new(label))
        };
    }

    private sealed record ObservedObject(string Name, WeakReference Reference)
    {
        internal bool IsAlive => Reference.IsAlive;
    }

    private static bool WaitFor(Func<bool> ready)
    {
        var timer = Stopwatch.StartNew();
        do
        {
            Drain();
            if (ready()) return true;
        } while (timer.ElapsedMilliseconds < 3000);
        return false;
    }
}
