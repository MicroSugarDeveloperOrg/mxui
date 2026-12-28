using System.Diagnostics;
using MicroSugar.Mxui.GTK.Rendering;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class NativeDamageRegionTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod, TestCategory("GtkDisplay")]
    public void NativeCairoFrameKeepsTheGapBetweenInvalidatedRectangles()
    {
        Gtk.Application.Init();

        using var window = new Gtk.Window { Title = "GTK3 Cairo damage regions" };
        using var host = new GtkRenderSurfaceHost();
        window.Add((Gtk.Widget)host.PlatformView.View!);
        window.SetDefaultSize(960, 600);
        host.SetFrame(new Rect(0, 0, 960, 600));
        window.ShowAll();
        try
        {
            WaitForEvents(250);
            Assert.IsTrue(host.IsAvailable && host.IsVisible);
            var feature = host.GetFeature<IRenderSurfaceRegionDamageFeature>();
            Assert.IsNotNull(feature);
            var left = new Rect(80, 90, 40, 35);
            var right = new Rect(380, 90, 40, 35);
            var gap = new Rect(200, 95, 20, 20);
            IReadOnlyList<Rect>? acquired = null;
            host.Exposed += (_, args) => acquired ??= args.Regions;

            feature.SetDamageRegions(new[] { left, right });
            host.RequestFrame();
            WaitForEvents(1_000, () => acquired is not null);

            Assert.IsNotNull(acquired);
            TestContext.WriteLine($"Scale {host.Info.ScaleX}×. Native Cairo acquired {string.Join(", ", acquired)}.");
            bool Covers(Rect target) => acquired.Any(rectangle => rectangle.Left <= target.Left &&
                rectangle.Top <= target.Top && rectangle.Right >= target.Right && rectangle.Bottom >= target.Bottom);
            Assert.IsTrue(Covers(left));
            Assert.IsTrue(Covers(right));
            Assert.IsFalse(acquired.Any(rectangle => rectangle.Right > gap.Left &&
                rectangle.Left < gap.Right && rectangle.Bottom > gap.Top && rectangle.Top < gap.Bottom));
        }
        finally { window.Remove((Gtk.Widget)host.PlatformView.View!); window.Destroy(); }
    }

    private static void WaitForEvents(int milliseconds, Func<bool>? done = null)
    {
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < milliseconds && done?.Invoke() != true)
        {
            while (Gtk.Application.EventsPending()) Gtk.Application.RunIteration(false);
            Thread.Sleep(3);
        }
    }
}
