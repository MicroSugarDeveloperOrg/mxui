using MicroSugar.Mxui.GTK4;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.GTK4.Render.Tests;

[TestClass]
public class Gtk4PlatformServiceTests
{
    [TestMethod]
    public void WindowDisplayWatchIsIdempotentAndStopsLateCallbacks()
    {
        var id = "first"; var changes = 0;
        var watch = new Gtk4WindowDisplayWatch(() => id, () => changes++);
        watch.Start(); watch.Start(); Assert.AreEqual(1, changes);
        watch.Refresh(); Assert.AreEqual(1, changes);
        id = "second"; watch.Refresh(); Assert.AreEqual(2, changes);
        watch.Stop(); watch.Stop();
        id = "third"; watch.Refresh(); Assert.AreEqual(2, changes);
        watch.Start(); Assert.AreEqual(3, changes); watch.Stop();
    }
    [TestMethod]
    public void WindowsGtkUnitsAreProjectedToCoreDipWithoutChangingWindowDpiMode()
    {
        var bounds = Displays.ProjectBounds(new Rect(-1920, 0, 1920, 1080), 1, 1.5);
        Assert.AreEqual(-1280d, bounds.X); Assert.AreEqual(1280d, bounds.Width); Assert.AreEqual(720d, bounds.Height);
    }
    [TestMethod]
    public void LinuxMonitorLogicalCoordinatesAreNotScaledAgain()
    {
        var source = new Rect(1920, -100, 1600, 900);
        Assert.AreEqual(source, Displays.ProjectBounds(source, 2, 2));
        Assert.AreEqual(source, Displays.ProjectBounds(source, 1.5, 1.5));
    }
    [TestMethod]
    public void InvalidScaleFallsBackWithoutNaNCoordinates()
    {
        var source = new Rect(0, 0, 1100, 760);
        Assert.AreEqual(source, Displays.ProjectBounds(source, double.NaN, double.PositiveInfinity));
    }
    [TestMethod]
    public void PointQueryRespectsNegativeCoordinatesAndExclusiveEdges()
    {
        var left = new Display("left", false, new Rect(-100, 0, 100, 100), null, 1);
        var right = new Display("right", true, new Rect(0, 0, 100, 100), null, 1);
        Display[] all = [left, right];
        Assert.AreSame(left, Displays.FindAtPoint(all, -1, 50));
        Assert.AreSame(right, Displays.FindAtPoint(all, 0, 50));
        Assert.IsNull(Displays.FindAtPoint(all, 100, 50));
        Assert.IsNull(Displays.FindAtPoint(all, double.NaN, 0));
    }
    [TestMethod]
    public void Gtk4ClipboardReportsImageReadAndWriteWithoutInitializingNativeRuntime()
    {
        using var clipboard = new Gtk4ClipboardPlatform();
        Assert.IsTrue(clipboard.IsImageSupported);
        Assert.IsTrue(clipboard.GetCapabilities().HasFlag(ClipboardCapabilities.WriteImage));
        Assert.IsTrue(clipboard.GetCapabilities().HasFlag(ClipboardCapabilities.ReadImage));
    }
}
