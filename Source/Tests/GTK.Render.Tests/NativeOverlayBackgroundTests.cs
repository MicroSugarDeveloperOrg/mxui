using System.Diagnostics;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.GTK.Native.Gtk;
using MicroSugar.Mxui.GTK.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class NativeOverlayBackgroundTests
{
    [TestMethod, TestCategory("GtkDisplay")]
    [DataRow(false)]
    [DataRow(true)]
    public void OverlayClipPreservesUnderlyingDrawingAcrossColorChangesAndRemount(bool drawingOwnWindow)
    {
        Gtk.Application.Init();
        using var window = new Gtk.Window { Title = "GTK3 native overlay background" };
        using var outer = new Overlay();
        using var area = new DrawingArea { HasWindow = drawingOwnWindow };
        var color = (R: 0.10, G: 0.15, B: 0.20);
        var draw = new MicroSugar.Mxui.GTK.Native.Gdk.EventSignal(area.Handle, "draw", cr =>
        {
            using var context = MicroSugar.Mxui.GTK.Native.Cairo.Drawing.Context.Borrow(cr);
            context.SetSourceRGB(color.R, color.G, color.B);
            context.Paint();
            return false;
        }, after: false);
        outer.Add(area); window.Add(outer); window.SetDefaultSize(720, 540);
        using var feature = new GtkNativeOverlay(outer);
        using var slot = feature.CreateSlot();
        using var native = new MicroSugar.Mxui.GTK.Layout();
        using var label = new Label { Text = "Native label" }; native.Add(label); label.Show();
        Assert.IsTrue(slot.Mount(native, true)); window.ShowAll();
        try
        {
            foreach (var next in new[] { (0.10, 0.15, 0.20), (0.85, 0.80, 0.75), (0.18, 0.22, 0.26) })
            {
                color = next; area.QueueDraw();
                slot.Update(new Rect(80, 90, 320, 170), new Rect(100, 110, 240, 130), true);
                Settle();
                if (OperatingSystem.IsWindows())
                {
                    Assert.IsFalse(native.Window.HasNative, "DPI queries must leave the overlay client-side.");
                    Assert.AreEqual(MicroSugar.Mxui.GTK.Dpi.FactorOf(window), MicroSugar.Mxui.GTK.Dpi.FactorOf(native), 0.001);
                    Assert.AreEqual(MicroSugar.Mxui.GTK.Dpi.OsScaleOf(window), MicroSugar.Mxui.GTK.Dpi.OsScaleOf(native), 0.001);
                    Assert.IsFalse(native.Window.HasNative, "Reading DPI must not create a child HWND.");
                }
                AssertPixel(native, 100, 70, color);
                slot.Unmount(); Assert.IsNull(native.Parent);
                Settle(); AssertPixel(window, 200, 180, color);
                Assert.IsTrue(slot.Mount(native, true));
            }
        }
        finally { draw.Disconnect(area.Handle); slot.Unmount(); native.Remove(label); window.Destroy(); Settle(); }
    }

    [TestMethod, TestCategory("GtkDisplay")]
    public void PartialClipKeepsNegativeContentOffsetsAndItsOwnSize()
    {
        Gtk.Application.Init();
        using var window = new Gtk.Window { Title = "Native viewport clipping" };
        using var outer = new Overlay(); using var area = new DrawingArea();
        outer.Add(area); window.Add(outer); window.SetDefaultSize(720, 540);
        using var feature = new GtkNativeOverlay(outer); using var slot = feature.CreateSlot();
        using var native = new DrawingArea();
        Assert.IsTrue(slot.Mount(native, true)); window.ShowAll();
        try
        {
            foreach (var offset in new[] { 0, 20, 80, 0 })
            {
                slot.Update(new Rect(40 - offset, 50 - offset, 320, 170), new Rect(40, 50, 160, 90), true);
                Settle();
                var inner = native.Parent!; var clip = inner.Parent!;
                var factor = MicroSugar.Mxui.GTK.GtkViewLayout.GetLogicalToGtkScale(clip);
                // Compute each expected edge independently of the production helper.
                int Edge(int dip) => (int)Math.Round(dip * factor);
                Assert.AreEqual(Edge(40 + 160) - Edge(40), clip.AllocatedWidth);
                Assert.AreEqual(Edge(50 + 90) - Edge(50), clip.AllocatedHeight);
                Assert.IsTrue(inner.TranslateCoordinates(clip, 0, 0, out var x, out var y));
                Assert.AreEqual(Edge(40 - offset) - Edge(40), x);
                Assert.AreEqual(Edge(50 - offset) - Edge(50), y);
            }
        }
        finally { slot.Unmount(); window.Destroy(); Settle(); }
    }

    private static void AssertPixel(Gtk.Widget window, int x, int y, (double R, double G, double B) color)
    {
        var pointer = OperatingSystem.IsWindows() ? CaptureWindows(window.Window.Handle, x, y, 1, 1)
            : CaptureLinux(window.Window.Handle, x, y, 1, 1);
        Assert.AreNotEqual(nint.Zero, pointer);
        using var image = new Gdk.Pixbuf(pointer);
        var channels = new[] { color.R, color.G, color.B };
        for (var i = 0; i < 3; i++)
            Assert.AreEqual((int)Math.Round(channels[i] * 255), (int)Marshal.ReadByte(image.Pixels, i), 3,
                "Native clipping must not add an opaque theme-independent background above drawing content.");
    }

    private static void Settle()
    {
        var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < 180)
        {
            while (Gtk.Application.EventsPending()) Gtk.Application.RunIteration(false);
            Thread.Sleep(3);
        }
    }
    [DllImport("libgdk-3-0.dll", EntryPoint = "gdk_pixbuf_get_from_window", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint CaptureWindows(nint window, int x, int y, int width, int height);
    [DllImport("libgdk-3.so.0", EntryPoint = "gdk_pixbuf_get_from_window", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint CaptureLinux(nint window, int x, int y, int width, int height);
}
