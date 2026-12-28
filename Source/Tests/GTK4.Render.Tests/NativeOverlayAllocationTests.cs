using System.Diagnostics;
using Gtk;
using MicroSugar.Mxui.GTK4;
using MicroSugar.Mxui.GTK4.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class NativeOverlayAllocationTests
{
    [TestMethod, TestCategory("GtkDisplay")]
    [DataRow(false)]
    [DataRow(true)]
    public void NativeLayoutReceivesItsFullFrameAcrossClippingResizeAndRemount(bool factory)
    {
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK display is required.");
        using var window = Gtk.Window.New();
        using var outer = Overlay.New();
        outer.SetChild(DrawingArea.New());
        window.SetDefaultSize(720, 540); window.SetChild(outer);
        using var overlay = new Gtk4NativeOverlay(outer);
        var nativeLayout = new Layout();
        using var native = nativeLayout.Widget;
        var label = Label.New("Native overlay allocation regression");
        nativeLayout.Add(label, -1);
        nativeLayout.SetChildFrame(label, new Rect(0, 0, 200, 28));
        using var slot = overlay.CreateSlot();
        Assert.IsTrue(slot.Mount(native, factory));
        window.Present();
        try
        {
            for (var cycle = 0; cycle < 3; cycle++)
            {
                var frame = new Rect(0, 0, 320 + cycle * 24, 170 + cycle * 8);
                if (!factory) GtkFrameHosts.From(native.GetParent())!.SetChildFrame(native, frame);
                slot.Update(new Rect(30, 60, frame.Width, frame.Height), new Rect(30, 80, frame.Width - 20, 120), true);
                Settle();
                Assert.IsTrue(native.GetMapped());
                var scale = GtkViewLayout.GetLogicalToGtkScale(native);
                Assert.AreEqual((int)Math.Ceiling(frame.Width * scale), native.GetWidth(), "A Fixed must not allocate a Mxui Layout as its default 1px request.");
                Assert.AreEqual((int)Math.Ceiling(frame.Height * scale), native.GetHeight());
                Assert.IsGreaterThan(1, label.GetWidth());
                Assert.IsGreaterThan(1, label.GetHeight());
                slot.Update(new Rect(30, 60, frame.Width, frame.Height), new Rect(30, 80, frame.Width - 20, 120), false);
                Settle(); Assert.IsFalse(native.GetMapped());
                slot.Unmount(); Assert.IsNull(native.GetParent());
                Assert.IsTrue(slot.Mount(native, factory));
            }
        }
        finally
        {
            slot.Unmount(); nativeLayout.Clear(); window.Destroy(); Settle();
        }
    }

    [TestMethod, TestCategory("GtkDisplay")]
    public void SnapshotGeometryIsDeferredAndCannotTouchARetiredSlot()
    {
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK display is required.");
        var pending = new Queue<Action>();
        using var scheduler = Gtk4NativeDrawingPhase.OverridePostForTesting(pending.Enqueue);
        using var outer = Overlay.New();
        outer.SetChild(DrawingArea.New());
        using var overlay = new Gtk4NativeOverlay(outer);
        using var native = Label.New("Borrowed native widget");
        using var slot = overlay.CreateSlot();
        Assert.IsTrue(slot.Mount(native, true));
        using (Gtk4NativeDrawingPhase.Enter())
        {
            slot.Update(new Rect(10, 20, 320, 170), new Rect(10, 40, 300, 120), true);
            Assert.AreEqual(-1, WidthRequest(native), "Snapshot-time sync cannot invalidate native allocation.");
        }
        Assert.HasCount(1, pending); pending.Dequeue()();
        Assert.IsGreaterThan(0, WidthRequest(native));
        using (Gtk4NativeDrawingPhase.Enter())
            slot.Update(new Rect(0, 0, 400, 200), new Rect(0, 0, 400, 200), true);
        slot.Dispose();
        var before = WidthRequest(native); pending.Dequeue()();
        Assert.AreEqual(before, WidthRequest(native)); Assert.IsNull(native.GetParent());
    }

    private static int WidthRequest(Widget widget)
    {
        widget.GetSizeRequest(out var width, out _);
        return width;
    }

    private static void Settle()
    {
        var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < 180)
        {
            while (GLib.MainContext.Default().Pending()) GLib.MainContext.Default().Iteration(false);
            Thread.Sleep(4);
        }
    }
}
