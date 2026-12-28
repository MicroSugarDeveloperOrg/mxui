using System;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.GTK;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class Gtk3DpiTests
{
    [TestMethod]
    public void RoundedLayoutUsesSharedEdgesInsteadOfRoundingEachLength()
    {
        // at 175% with GDK_SCALE=2, 73.5 + 605.5 must end at 679, not 680.
        Assert.AreEqual((74, 605), MicroSugar.Mxui.GTK.Layout.RoundEdges(84, 692, 0.875));
        foreach (var factor in new[] { 0.5, 0.875, 1, 1.25, 1.5, 1.75, 2 })
        for (int height = 700; height <= 703; height++)
        {
            var extent = height / factor - 24;
            var parent = MicroSugar.Mxui.GTK.Layout.RoundEdges(12, extent, factor);
            var header = MicroSugar.Mxui.GTK.Layout.RoundEdges(12, 84, factor);
            var body = MicroSugar.Mxui.GTK.Layout.RoundEdges(96, extent - 84, factor);
            Assert.AreEqual(header.Start + header.Length, body.Start);
            Assert.AreEqual(parent.Start + parent.Length, body.Start + body.Length);
        }
    }

    [TestMethod]
    public void DensityReplayDoesNotResizeWindowManagerOwnedGeometry()
    {
        Assert.IsTrue(WindowHandler.ShouldResizeForDensity(0));
        Assert.IsTrue(WindowHandler.ShouldResizeForDensity(Gdk.WindowState.Focused));
        Assert.IsFalse(WindowHandler.ShouldResizeForDensity(Gdk.WindowState.Maximized));
        Assert.IsFalse(WindowHandler.ShouldResizeForDensity(Gdk.WindowState.Maximized | Gdk.WindowState.Focused));
        Assert.IsFalse(WindowHandler.ShouldResizeForDensity(Gdk.WindowState.Fullscreen));
        Assert.IsFalse(WindowHandler.ShouldResizeForDensity(Gdk.WindowState.Iconified));
    }
    [TestMethod]
    public void WindowPositionConversionPreservesNegativeCoordinates()
    {
        Assert.AreEqual(-11, Dpi.PositionToPixelAtFactor(-11 / 1.5, 1.5));
        Assert.AreEqual(-2880, Dpi.PositionToPixelAtFactor(-1920, 1.5));
        Assert.AreEqual(0, Dpi.PositionToPixelAtFactor(0, 1.5));
        Assert.AreEqual(150, Dpi.PositionToPixelAtFactor(100, 1.5));
        Assert.AreEqual(0, Dpi.PositionToPixelAtFactor(double.NaN, 1));
        Assert.AreEqual(int.MinValue, Dpi.PositionToPixelAtFactor(double.NegativeInfinity, 1));
        Assert.AreEqual(int.MaxValue, Dpi.PositionToPixelAtFactor(double.PositiveInfinity, 1));
    }

    [TestMethod]
    public void ScrollExtentUsesSameGtkPixelsAsChildFrames()
    {
        // A 1334 DIP menu still overflows a maximized 1400 GTK-pixel viewport at 150%.
        Assert.AreEqual(2001, ScrollViewerHandler.ContentExtentToPixel(1334, 1.5));
        Assert.AreEqual(1001, ScrollViewerHandler.ContentExtentToPixel(667, 1.5));
        Assert.AreEqual(667, ScrollViewerHandler.ContentExtentToPixel(667, 1));
        Assert.AreEqual(1, ScrollViewerHandler.ContentExtentToPixel(0, 1.5));
        Assert.AreEqual(int.MaxValue, ScrollViewerHandler.ContentExtentToPixel(double.PositiveInfinity, 1));
    }

    [TestMethod]
    public void SameLogicalFrameRequiresAllocationWhenDensityChanges()
    {
        var frame = new Rect(10, 20, 220, 40);
        Assert.IsFalse(Layout.RequiresReallocation(frame, 1.5, frame, 1.5));
        Assert.IsTrue(Layout.RequiresReallocation(frame, 1.5, frame, 1.0));
        Assert.IsTrue(Layout.RequiresReallocation(frame, 1.0, new Rect(10, 20, 221, 40), 1.0));
    }

    [TestMethod]
    public void NativeFontDpiUsesLogicalToGtkScale()
    {
        Assert.AreEqual(96, WindowHandler.FontDpiFor(1));
        Assert.AreEqual(144, WindowHandler.FontDpiFor(1.5));
        Assert.AreEqual(108, WindowHandler.FontDpiFor(2.25 / 2));
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Win32Message
    {
        public IntPtr Hwnd;
        public uint Message;
        public IntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public int X;
        public int Y;
    }

    [TestMethod]
    public void DpiChangedMessageSchedulesWindowSync()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return;

        IntPtr memory = Marshal.AllocHGlobal(Marshal.SizeOf<Win32Message>());
        try
        {
            Marshal.StructureToPtr(new Win32Message { Message = 0x02E0 }, memory, false);
            Assert.IsTrue(Gtk3MoveInterop.IsMoveMessage(memory));

            Marshal.StructureToPtr(new Win32Message { Message = 0x0231 }, memory, false);
            Assert.IsTrue(Gtk3MoveInterop.IsMoveSizeStart(memory));
            Assert.IsFalse(Gtk3MoveInterop.IsMoveSizeEnd(memory));

            Marshal.StructureToPtr(new Win32Message { Message = 0x0232 }, memory, false);
            Assert.IsTrue(Gtk3MoveInterop.IsMoveSizeEnd(memory));

            Marshal.StructureToPtr(new Win32Message { Message = 0x000F }, memory, false);
            Assert.IsFalse(Gtk3MoveInterop.IsMoveMessage(memory));
        }
        finally
        {
            Marshal.FreeHGlobal(memory);
        }
    }
}
