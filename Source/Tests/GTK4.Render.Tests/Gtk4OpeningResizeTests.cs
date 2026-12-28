using System.Diagnostics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.GTK4;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class Gtk4OpeningResizeTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod, TestCategory("GtkDisplay")]
    public void ResizeImmediatelyAfterShowSurvivesOpeningConfigure()
    {
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK4 display is required.");
        var previous = MxuiApplication.SharedApplication;
        try
        {
            ApplicationBuilder.UseMxuiApp<ResizeApplication>()
                .Use(() => new ApplicationLifeCycle()).UseDispatcher<MxuiDispatcher>()
                .UseViewHandler(() => new ViewHandlerProvider()).Build();
            using var window = new Window { Width = 420, Height = 300 };
            var native = (Gtk.Window)window.Handler!.PlatformView!.View!;
            bool painted = false;
            GObject.SignalHandler<Gdk.FrameClock> afterPaint = (_, _) => painted = true;
            window.Show();
            var clock = native.GetFrameClock()!;
            clock.OnAfterPaint += afterPaint;
            try
            {
                window.Width = 500;
                window.Height = 380;
                window.Width = 520;
                Assert.IsTrue(Gtk4TestFrames.WaitUntil(() => painted), "The opening frame must be painted.");
                var expectedWidth = Dpi.ToGtkSize(520, native);
                var expectedHeight = Dpi.ToGtkSize(380, native);
                var settled = Stopwatch.StartNew();
                var reached = Gtk4TestFrames.WaitUntil(() =>
                {
                    if (native.GetWidth() != expectedWidth || native.GetHeight() != expectedHeight)
                    {
                        settled.Restart();
                        return false;
                    }
                    return settled.ElapsedMilliseconds >= 400;
                });
                TestContext.WriteLine($"Display={native.GetDisplay().GetName()}, active={native.IsActive}, " +
                    $"default={native.DefaultWidth}x{native.DefaultHeight}, widget={native.GetWidth()}x{native.GetHeight()}.");
                Assert.IsTrue(reached, $"Expected {expectedWidth}x{expectedHeight}; actual {native.GetWidth()}x{native.GetHeight()}, active={native.IsActive}.");
            }
            finally
            {
                clock.OnAfterPaint -= afterPaint;
                window.Close();
            }
        }
        finally
        {
            typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
        }
    }

    private sealed class ResizeApplication : MxuiApplication
    {
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
}
