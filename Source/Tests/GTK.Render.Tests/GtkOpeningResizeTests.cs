using System.Diagnostics;
using MicroSugar.Mxui.GTK;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class GtkOpeningResizeTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod, TestCategory("GtkDisplay")]
    public void ResizeImmediatelyAfterShowKeepsBothRequestedDimensions()
    {
        Gtk3DpiInterop.TryEnablePerMonitorAwareness();
        try { Gtk.Application.Init(); }
        catch (DllNotFoundException error) { Assert.Inconclusive(error.Message); }
        var previous = MxuiApplication.SharedApplication;
        try
        {
            ApplicationBuilder.UseMxuiApp<ResizeApplication>()
                .Use(() => new ApplicationLifeCycle()).UseDispatcher<MxuiDispatcher>()
                .UseViewHandler(() => new ViewHandlerProvider()).Build();
            using var window = new Window { Width = 420, Height = 300 };
            var native = (Gtk.Window)window.Handler!.PlatformView!.View!;
            var expected = (Dpi.ToPixel(520, native), Dpi.ToPixel(380, native));
            window.Show();
            try
            {
                window.Width = 500;
                window.Height = 380;
                window.Width = 520;
                var actual = ObserveSize(native);
                TestContext.WriteLine($"Display={native.Display.Name}, expected={expected}, actual={actual}.");
                Assert.AreEqual(expected, actual);
            }
            finally { window.Close(); }
        }
        finally
        {
            typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
        }
    }

    private static (int Width, int Height) ObserveSize(Gtk.Window window)
    {
        var elapsed = Stopwatch.StartNew();
        while (elapsed.ElapsedMilliseconds < 700)
        {
            for (int dispatch = 0; dispatch < 100 && Gtk.Application.EventsPending(); dispatch++)
                Gtk.Application.RunIteration(false);
            Thread.Sleep(1);
        }
        Assert.IsTrue(window.IsMapped);
        window.GetSize(out int width, out int height);
        return (width, height);
    }

    private sealed class ResizeApplication : MxuiApplication
    {
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
}
