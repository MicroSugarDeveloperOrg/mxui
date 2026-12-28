using MicroSugar.Mxui.GTK;
using MicroSugar.Mxui.GTK.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize, TestCategory("GtkDisplay")]
public class GtkFractionalFrameTests
{
    [TestInitialize]
    public void Initialize()
    {
        Gtk3DpiInterop.TryEnablePerMonitorAwareness();
        Gtk.Application.Init();
    }

    // Exercise the same fractional GTK edges at any desktop scale, including Linux 1x.
    // Independently rounding the second length gives 231 + 70 = 301 instead of 300.
    private static Rect Frame(Gtk.Widget view, double start, double length)
    {
        var f = Dpi.FactorOf(view);
        return new Rect(start / f, start / f, length / f, length / f);
    }

    private static void AssertAdjacentRequests(Action<Gtk.Widget, Rect> apply)
    {
        using var first = new Gtk.DrawingArea();
        using var second = new Gtk.DrawingArea();
        apply(first, Frame(first, 0, 230.6));
        apply(second, Frame(second, 230.6, 69.6));
        var a = N3.WidgetLayout.Request(first.Handle);
        var b = N3.WidgetLayout.Request(second.Handle);
        Assert.AreEqual((231, 231), a);
        Assert.AreEqual((300, 300), (a.Width + b.Width, a.Height + b.Height));
    }

    [TestMethod]
    public void ViewLayoutRequestsEndAtSharedFractionalEdges()
        => AssertAdjacentRequests(GtkViewLayout.ApplyFrame);

    [TestMethod]
    public void PopupContentRequestsEndAtSharedFractionalEdges()
        => AssertAdjacentRequests(new PopupHandler().ApplyContentFrame);

    [TestMethod]
    public void CanvasMovesAndSizesFromTheSameFractionalEdges()
    {
        using var window = new Gtk.Window("GTK fractional canvas");
        using var canvas = CanvasHost.Create(new Gtk.Fixed());
        using var a = new Gtk.DrawingArea();
        using var b = new Gtk.DrawingArea();
        using var overflow = new Gtk.DrawingArea();
        window.Add(canvas);
        window.SetDefaultSize(300, 300);
        foreach (var child in new[] { a, b, overflow })
            A3.gtk_fixed_put(canvas.Handle, child.Handle, 0, 0);
        try
        {
            window.ShowAll();
            var host = GtkFrameHosts.From(canvas)!;
            GtkViewLayout.ApplyFrame(a, Frame(a, 0, 230.6));
            host.SetChildFrame(b, Frame(b, 230.6, 69.6));
            host.SetChildFrame(overflow, Frame(overflow, -4.6, 10));
            Settle();
            AssertPosition(a, canvas, 0);
            AssertPosition(b, canvas, 231);
            AssertPosition(overflow, canvas, -5);
            Assert.AreEqual((231, 231), N3.Allocation.Size(a.Handle));
            Assert.AreEqual((69, 69), N3.Allocation.Size(b.Handle));
            Assert.AreEqual((300, 300), N3.Allocation.Size(canvas.Handle));
        }
        finally { CanvasHost.Release(canvas); window.Destroy(); }
    }

    [TestMethod]
    public void OverlayClipsShareEdgesAndPreserveNegativeContentOffset()
    {
        using var window = new Gtk.Window("GTK fractional overlay");
        using var outer = new Gtk.Overlay();
        using var area = new Gtk.DrawingArea();
        outer.Add(area);
        window.Add(outer);
        window.SetDefaultSize(300, 300);
        using var overlay = new GtkNativeOverlay(outer);
        using var first = overlay.CreateSlot();
        using var second = overlay.CreateSlot();
        using var a = new Gtk.DrawingArea();
        using var b = new Gtk.DrawingArea();
        Assert.IsTrue(first.Mount(a, true));
        Assert.IsTrue(second.Mount(b, true));
        try
        {
            window.ShowAll();
            var start = Frame(outer, 0, 230.6);
            first.Update(start, start, true);
            second.Update(Frame(outer, 210.4, 89.8), Frame(outer, 230.6, 69.6), true);
            Settle();
            var left = A3.gtk_widget_get_parent(A3.gtk_widget_get_parent(a.Handle));
            var inner = A3.gtk_widget_get_parent(b.Handle);
            var right = A3.gtk_widget_get_parent(inner);
            Assert.AreEqual((231, 231), N3.Allocation.Size(left));
            Assert.AreEqual((69, 69), N3.Allocation.Size(right));
            Assert.IsTrue(N3.Allocation.Translate(right, outer.Handle, 0, 0, out int x, out int y));
            Assert.AreEqual((231, 231), (x, y));
            Assert.IsTrue(N3.Allocation.Translate(inner, right, 0, 0, out x, out y));
            Assert.AreEqual((-21, -21), (x, y));
            Assert.AreEqual((90, 90), N3.Allocation.Size(b.Handle));
            Assert.AreEqual((300, 300), N3.Allocation.Size(outer.Handle));
        }
        finally { second.Unmount(); first.Unmount(); window.Destroy(); }
    }

    private static void AssertPosition(Gtk.Widget child, Gtk.Widget parent, int expected)
    {
        Assert.IsTrue(N3.Allocation.Translate(child.Handle, parent.Handle, 0, 0, out int x, out int y));
        Assert.AreEqual((expected, expected), (x, y));
    }

    private static void Settle()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < 250)
        {
            while (Gtk.Application.EventsPending()) Gtk.Application.RunIteration(false);
            Thread.Sleep(3);
        }
    }
}
