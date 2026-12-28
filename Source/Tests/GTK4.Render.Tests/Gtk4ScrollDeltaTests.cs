using MicroSugar.Mxui.GTK4;
using System.Reflection;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class Gtk4ScrollDeltaTests
{
    [TestMethod]
    public void WheelStepsIgnoreDpiWhileSurfacePixelsConvertToDipWithoutNativeRuntime()
    {
        // Test-only reflection; no native widget, display or GTK runtime is initialized.
        var method = typeof(GtkScrollInput).GetMethod("Normalize", BindingFlags.Static | BindingFlags.NonPublic)!;
        (double X, double Y) Delta(bool surface, double scale)
            => ((double, double))method.Invoke(null, [1d, -2d, surface, scale])!;
        Assert.AreEqual((-120d, 240d), Delta(false, 1));
        Assert.AreEqual((-120d, 240d), Delta(false, 1.5));
        Assert.AreEqual((-1d, 2d), Delta(true, 1));
        Assert.AreEqual((-2d / 3, 4d / 3), Delta(true, 1.5));
    }
}
