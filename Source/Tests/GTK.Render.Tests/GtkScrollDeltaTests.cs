using MicroSugar.Mxui.GTK;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class GtkScrollDeltaTests
{
    [TestMethod]
    public void DiscreteAndSmoothStepsUseTheSameDirectionAndSupportBothAxesWithoutNativeRuntime()
    {
        Assert.AreEqual((0d, 120d), GtkScrollInput.Normalize(Gdk.ScrollDirection.Up, 0, 0));
        Assert.AreEqual((0d, -120d), GtkScrollInput.Normalize(Gdk.ScrollDirection.Down, 0, 0));
        Assert.AreEqual((120d, 0d), GtkScrollInput.Normalize(Gdk.ScrollDirection.Left, 0, 0));
        Assert.AreEqual((-120d, 0d), GtkScrollInput.Normalize(Gdk.ScrollDirection.Right, 0, 0));
        Assert.AreEqual((-2.5d, 5d), GtkScrollInput.Normalize(Gdk.ScrollDirection.Smooth, .25, -.5, touchpad: true));
        Assert.AreEqual((-30d, 60d), GtkScrollInput.Normalize(Gdk.ScrollDirection.Smooth, .25, -.5));
        Assert.AreEqual((0d, 0d), GtkScrollInput.Normalize(Gdk.ScrollDirection.Smooth, 0, 0));
    }
}
