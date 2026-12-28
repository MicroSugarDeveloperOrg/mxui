using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MicroSugar.Mxui;
using MicroSugar.Mxui.PlatformInput;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace WinForms.Render.Tests;

[TestClass]
public sealed class WindowGpuInputRegionTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void PresentationRecoveryPreservesInputWindowAndRepublishesShape(bool software) => Sta(() =>
    {
        using var window = Window();
        using var input = new WindowsIndependentInputRegion(window.Handle, software);
        var handle = window.Handle; var old = input.PresentationWindow;
        input.Configure(new(new WindowShapeRectangle(new(.5, 0, .5, 1))), false);
        input.RecreatePresentation();
        Assert.AreEqual(handle, window.Handle); Assert.IsTrue(IsWindow(handle));
        Assert.AreNotEqual(old, input.PresentationWindow); Assert.IsFalse(IsWindow(old));
        Assert.IsFalse(Contains(handle, 20, 20)); Assert.IsTrue(Contains(handle, 400, 20));
        Assert.IsFalse(HasRegion(input.PresentationWindow));
        Assert.AreEqual(software ? 0x80020L : 0x280020L, (long)GetWindowLongPtrW(input.PresentationWindow, -20) & 0x280020L);
    });
    [TestMethod]
    public void SoftwareVisualWindowUsesLayeredPixelsWithoutGpuRedirectionAndIgnoresTheInputMask() => Sta(() =>
    {
        using var window = Window();
        using var input = new WindowsIndependentInputRegion(window.Handle, softwarePresentation: true);
        input.Configure(new(new WindowShapeRectangle(new(.5, 0, .5, 1))), false);
        Assert.AreEqual(0x80020L, (long)GetWindowLongPtrW(input.PresentationWindow, -20) & 0x280020L);
        Assert.IsFalse(HasRegion(input.PresentationWindow), "A software input hole must not clip the visible image.");
        Assert.IsFalse(Contains(window.Handle, 20, 20)); Assert.IsTrue(Contains(window.Handle, 400, 20));
    });
    // Hidden native windows: contract tests, not real touch/pen or GPU pixel acceptance.
    [TestMethod]
    public void RegionIsPublishedWithoutAnyPointerMovementAndDoesNotClipPresentation() => Sta(() =>
    {
        using var window = Window();
        var original = GetWindowLongPtrW(window.Handle, -20);
        using var input = new WindowsIndependentInputRegion(window.Handle);
        input.Configure(new(new WindowShapeRectangle(new(.25, .25, .5, .5))), false);
        Assert.IsFalse(Contains(window.Handle, 10, 10));
        Assert.IsTrue(Contains(window.Handle, 240, 160));
        Assert.AreEqual(original, GetWindowLongPtrW(window.Handle, -20));
        Assert.IsFalse(HasRegion(input.PresentationWindow), "Only the input HWND is clipped; GPU pixels remain independent.");
        Assert.AreEqual(0x280020L, (long)GetWindowLongPtrW(input.PresentationWindow, -20) & 0x280020L);
        Assert.AreEqual(0x08000000L, (long)GetWindowLongPtrW(input.PresentationWindow, -16) & 0x08000000L,
            "The presentation HWND is disabled for every native pointer type.");
        input.Configure(new(new WindowShapeRectangle(new(0, 0, .1, 1))), false);
        Assert.IsTrue(Contains(window.Handle, 10, 10));
        Assert.IsFalse(Contains(window.Handle, 240, 160));
        input.Configure(null, false);
        Assert.IsFalse(HasRegion(window.Handle));
    });

    [TestMethod]
    public void EmptyRegionWholeTransparencyAndShapeAreIndependent() => Sta(() =>
    {
        using var window = Window();
        using var input = new WindowsIndependentInputRegion(window.Handle);
        input.Configure(new(), false);
        Assert.IsFalse(Contains(window.Handle, 240, 160));
        Assert.IsFalse(HasRegion(input.PresentationWindow));
        var shape = new WindowShape(new WindowShapeRectangle(new(0, 0, .5, 1)));
        input.Configure(new(new WindowShapeRectangle(new(0, .5, 1, .5))), false, shape);
        Assert.IsTrue(Contains(window.Handle, 100, 240));
        Assert.IsFalse(Contains(window.Handle, 300, 240));
        Assert.IsFalse(Contains(window.Handle, 100, 50));
        Assert.IsTrue(Contains(input.PresentationWindow, 100, 50), "Visible shape is not intersected with input geometry.");
        Assert.IsFalse(Contains(input.PresentationWindow, 300, 50));
        input.Configure(null, true, shape);
        Assert.IsFalse(Contains(window.Handle, 100, 50));
        Assert.IsTrue(Contains(input.PresentationWindow, 100, 50));
        input.Configure(null, false, shape);
        Assert.IsTrue(Contains(window.Handle, 100, 50));
    });

    [TestMethod]
    public void ResizeKeepsPresentationHandleAndReprojectsInput() => Sta(() =>
    {
        using var window = Window();
        using var input = new WindowsIndependentInputRegion(window.Handle);
        input.Configure(new(new WindowShapeRectangle(new(.5, 0, .5, 1))), false);
        var presentation = input.PresentationWindow;
        Assert.IsTrue(Contains(window.Handle, 300, 100));
        window.ClientSize = new(800, 400);
        input.Refresh();
        Assert.AreEqual(presentation, input.PresentationWindow);
        Assert.IsFalse(Contains(window.Handle, 300, 100));
        Assert.IsTrue(Contains(window.Handle, 600, 100));
        GetWindowRect(presentation, out var bounds);
        Assert.AreEqual(800, bounds.Right - bounds.Left);
        Assert.AreEqual(400, bounds.Bottom - bounds.Top);
    });

    [TestMethod]
    public void ClientMaskPreservesSystemChromeButWholeTransparencyExcludesIt() => Sta(() =>
    {
        using var window = Window(); window.FormBorderStyle = FormBorderStyle.Sizable;
        using var input = new WindowsIndependentInputRegion(window.Handle);
        input.Configure(new(), false);
        GetWindowRect(window.Handle, out var bounds);
        var origin = window.PointToScreen(System.Drawing.Point.Empty);
        Assert.IsTrue(Contains(window.Handle, window.Width / 2, (origin.Y - bounds.Top) / 2));
        Assert.IsFalse(Contains(window.Handle, origin.X - bounds.Left + 10, origin.Y - bounds.Top + 10));
        input.Configure(null, true);
        Assert.IsFalse(Contains(window.Handle, window.Width / 2, (origin.Y - bounds.Top) / 2));
    });

    [TestMethod]
    public void DisposeRestoresOriginalRegionAndDestroysOnlyPresentationWindow() => Sta(() =>
    {
        using var window = Window();
        var original = CreateRectRgn(5, 6, 70, 80);
        Assert.AreNotEqual(0, SetWindowRgn(window.Handle, original, false));
        var input = new WindowsIndependentInputRegion(window.Handle);
        var presentation = input.PresentationWindow;
        input.Configure(new(), true);
        input.Dispose(); input.Dispose();
        Assert.IsTrue(IsWindow(window.Handle));
        Assert.IsFalse(IsWindow(presentation));
        Assert.IsTrue(Contains(window.Handle, 10, 10));
        Assert.IsFalse(Contains(window.Handle, 100, 100));
        Assert.ThrowsExactly<ObjectDisposedException>(() => input.Configure(null, false));
    });

    [TestMethod]
    public void OwnerHandleDestructionReleasesPresentationWithoutExplicitApplicationDisposal() => Sta(() =>
    {
        using var window = Window();
        using var input = new WindowsIndependentInputRegion(window.Handle);
        var presentation = input.PresentationWindow;
        input.Configure(new(), false);
        window.Dispose();
        Assert.IsFalse(IsWindow(presentation));
        Assert.ThrowsExactly<ObjectDisposedException>(() => input.Configure(null, false));
    });

    private static Form Window() => new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new(480, 320), AutoScaleMode = AutoScaleMode.None };
    private static bool HasRegion(nint window)
    {
        var region = CreateRectRgn(0, 0, 0, 0);
        try { return GetWindowRgn(window, region) != 0; }
        finally { DeleteObject(region); }
    }
    private static bool Contains(nint window, int x, int y)
    {
        var region = CreateRectRgn(0, 0, 0, 0);
        try { Assert.AreNotEqual(0, GetWindowRgn(window, region)); return PtInRegion(region, x, y); }
        finally { DeleteObject(region); }
    }
    private static void Sta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var dpi = SetThreadDpiAwarenessContext(new nint(-4));
            try { action(); } catch (Exception error) { failure = error; }
            finally { if (dpi != 0) SetThreadDpiAwarenessContext(dpi); }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
    [DllImport("user32.dll", ExactSpelling = true)] private static extern nint GetWindowLongPtrW(nint window, int index);
    [DllImport("user32.dll")] private static extern nint SetThreadDpiAwarenessContext(nint context);
    [DllImport("user32.dll")] private static extern int GetWindowRgn(nint window, nint region);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(nint window, nint region, [MarshalAs(UnmanagedType.Bool)] bool redraw);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindow(nint window);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetWindowRect(nint window, out NativeRect bounds);
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("gdi32.dll")] private static extern nint CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool PtInRegion(nint region, int x, int y);
    [DllImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool DeleteObject(nint region);
}
