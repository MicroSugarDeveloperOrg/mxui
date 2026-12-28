using MicroSugar.Mxui.GTK4;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
[DoNotParallelize]
public class LayoutCallbackLifetimeTests
{
    [TestMethod]
    [TestCategory("GtkDisplay")]
    public void NativeLayoutCallbacksSurviveFullCollectionsAndDispatchToTheirOwnHost()
    {
        // Unlike the Cairo image tests, widgets need a display (Xvfb is sufficient on Linux).
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK display is required.");

        var first = new Layout();
        var second = new Layout();
        using var firstWidget = first.Widget;
        using var secondWidget = second.Widget;
        var firstAllocations = 0;
        var secondAllocations = 0;
        first.SizeAllocated = (_, _) => firstAllocations++;
        second.SizeAllocated = (_, _) => secondAllocations++;

        for (var iteration = 0; iteration < 8; iteration++)
        {
            first.SetContentSize(137 + iteration, 81 + iteration);
            second.SetContentSize(241 + iteration, 93 + iteration);
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);

            Assert.AreEqual(Gtk.SizeRequestMode.ConstantSize, firstWidget.GetRequestMode());
            Assert.AreEqual(Gtk.SizeRequestMode.ConstantSize, secondWidget.GetRequestMode());
            firstWidget.Measure(Gtk.Orientation.Horizontal, -1, out var firstMin, out var firstNatural, out _, out _);
            secondWidget.Measure(Gtk.Orientation.Vertical, -1, out var secondMin, out var secondNatural, out _, out _);
            Assert.AreEqual(137 + iteration, firstMin);
            Assert.AreEqual(firstMin, firstNatural);
            Assert.AreEqual(93 + iteration, secondMin);
            Assert.AreEqual(secondMin, secondNatural);

            firstWidget.Allocate(300 + iteration, 200 + iteration, -1, null);
            secondWidget.Allocate(400 + iteration, 250 + iteration, -1, null);
            Assert.AreEqual(iteration + 1, firstAllocations);
            Assert.AreEqual(iteration + 1, secondAllocations);
        }
    }
}
