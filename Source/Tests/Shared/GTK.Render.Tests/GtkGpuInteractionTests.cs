using MicroSugar.Mxui.GTK;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.ContractTests;

public partial class GtkGpuInteractionTests
{
    static partial void InitializeToolkit()
    {
        Gtk3DpiInterop.TryEnablePerMonitorAwareness();
        try { Gtk.Application.Init(); }
        catch (DllNotFoundException e) { Assert.Inconclusive("GTK3 native runtime required: " + e.Message); }
    }
    static partial void ShowWindow(Gtk.Window window) => window.ShowAll();
    static partial void HideWindow(Gtk.Window window) => window.Hide();
    static partial void ClickNavigation(RenderSampleGalleryWindow shell, int index)
        => ((Gtk.Button)shell.CategoryNavigation.Children[index].Handler!.PlatformView!.View!).Click();
    static partial void Pump()
    {
        for (var i = 0; i < 100 && Gtk.Application.EventsPending(); i++) Gtk.Application.RunIteration(false);
    }
    static partial void NativePointerClick(IRenderSurfaceHost host, Gtk.Window window, Point point)
    {
        var area = GtkHostWidgets.DrawingWidget(host);
        var factor = GtkViewLayout.GetLogicalToGtkScale(area);
        var template = (Gdk.EventButton)Gdk.EventHelper.New(Gdk.EventType.ButtonPress);
        template.Window = area.HasWindow ? area.Window : area.Window.Children.First(child => child.UserData == area.Handle);
        var pointer = (Gdk.EventButton)Gdk.EventHelper.Copy(template);
        template.Window = null; Gdk.EventHelper.Free(template);
        try
        {
            Gdk.EventHelper.SetDevice(pointer, Gdk.Display.Default.DefaultSeat.Pointer);
            pointer.Button = 1; pointer.X = point.X * factor; pointer.Y = point.Y * factor;
            Gtk.Main.DoEvent(pointer);
            pointer.Type = Gdk.EventType.ButtonRelease;
            Gtk.Main.DoEvent(pointer);
        }
        finally { Gdk.EventHelper.Free(pointer); }
    }

    // The test reads the visible window. GTK can drop the topmost style when
    // remapping it, so reapply after both shows but save the original only once.
    private sealed class NavigationWindow(Gtk.Window window, TestContext log) : IDisposable
    {
        private readonly bool _acceptFocus = window.AcceptFocus;
        private readonly bool _focusOnMap = window.FocusOnMap;
        private bool? _originalTopmost;
        private nint _hwnd, _hook;
        private HookProc? _filter;
        private int _blocked;

        // SWP_NOACTIVATE applies only to SetWindowPos. GTK can independently
        // activate the HWND on show, maximize or a synthetic in-process click.
        // Veto only activation of this Gallery on its own UI thread.
        private delegate nint HookProc(int code, nint hwnd, nint data);
        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();
        [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)]
        private static extern nint SetWindowsHookEx(int type, HookProc filter, nint module, uint thread);
        [DllImport("user32.dll")]
        private static extern nint CallNextHookEx(nint hook, int code, nint hwnd, nint data);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(nint hook);

        private nint FilterActivation(int code, nint hwnd, nint data)
        {
            if (code != 5 /* HCBT_ACTIVATE */ || hwnd != _hwnd)
                return CallNextHookEx(0, code, hwnd, data);
            _blocked++;
            return 1;
        }

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
        private static extern int GetWindowLong(nint hwnd, int index);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(nint hwnd, nint insertAfter, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")]
        private static extern nint GetForegroundWindow();

        private static bool IsTopmost(nint hwnd)
        {
            int style = GetWindowLong(hwnd, -20 /* GWL_EXSTYLE */);
            if (style == 0 && Marshal.GetLastPInvokeError() != 0)
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());
            return (style & 8 /* WS_EX_TOPMOST */) != 0;
        }

        private void SetTopmost(nint hwnd, bool topmost)
        {
            const uint noSize = 1, noMove = 2, noActivate = 0x10, noOwnerZOrder = 0x200;
            nint before = GetForegroundWindow();
            if (!SetWindowPos(hwnd, topmost ? -1 : -2 /* HWND_TOPMOST / HWND_NOTOPMOST */,
                0, 0, 0, 0, noSize | noMove | noActivate | noOwnerZOrder))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());
            bool actual = IsTopmost(hwnd);
            log.WriteLine($"Gallery topmost={actual}, foreground unchanged={before == GetForegroundWindow()}");
            Assert.AreEqual(topmost, actual);
        }

        public void Show()
        {
            MicroSugar.Mxui.GTK.Native.Abi.gtk_window_set_accept_focus(window.Handle, 0);
            MicroSugar.Mxui.GTK.Native.Abi.gtk_window_set_focus_on_map(window.Handle, 0);
            MicroSugar.Mxui.GTK.Native.Abi.gtk_widget_realize(window.Handle);
            _hwnd = DesktopWindowHandle(window.Window.Handle);
            Assert.AreNotEqual(nint.Zero, _hwnd);
            if (_hook == 0)
            {
                _filter = FilterActivation;
                _hook = SetWindowsHookEx(5 /* WH_CBT */, _filter, 0, GetCurrentThreadId());
                if (_hook == 0) throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());
            }
            _originalTopmost ??= IsTopmost(_hwnd);
            ShowWindow(window);
            SetTopmost(_hwnd, true);
        }

        public void Dispose()
        {
            try
            {
                if (_originalTopmost is bool original)
                    SetTopmost(DesktopWindowHandle(window.Window.Handle), original);
            }
            finally
            {
                try
                {
                    MicroSugar.Mxui.GTK.Native.Abi.gtk_window_set_focus_on_map(window.Handle, _focusOnMap ? 1 : 0);
                    MicroSugar.Mxui.GTK.Native.Abi.gtk_window_set_accept_focus(window.Handle, _acceptFocus ? 1 : 0);
                }
                finally
                {
                    if (_hook != 0 && !UnhookWindowsHookEx(_hook))
                        throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());
                    GC.KeepAlive(_filter);
                    log.WriteLine($"Gallery activation requests blocked={_blocked}");
                }
            }
        }
    }

    // A mapped GtkGLArea can keep rendering while Windows returns a stale
    // window surface. Hold the display only for this synchronous GPU test.
    private sealed class NavigationDisplay : IDisposable
    {
        private const uint Continuous = 0x80000000;
        private const uint DisplayRequired = 2;
        private readonly uint _previous;

        [DllImport("kernel32.dll")]
        private static extern uint SetThreadExecutionState(uint flags);

        public NavigationDisplay()
        {
            _previous = SetThreadExecutionState(Continuous | DisplayRequired);
            Assert.AreNotEqual(0u, _previous, "Cannot request an active display for GTK3 GPU presentation.");
            // Preserve any other requirements the test thread already had.
            if ((_previous & ~(Continuous | DisplayRequired)) != 0)
                SetThreadExecutionState(_previous | Continuous | DisplayRequired);
        }

        public void Dispose() => SetThreadExecutionState(_previous | Continuous);
    }

    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(nint window, ref System.Drawing.Point point);
    [DllImport("user32.dll")]
    private static extern nint WindowFromPoint(System.Drawing.Point point);
    [DllImport("user32.dll")]
    private static extern nint GetAncestor(nint window, uint flags);

    private static bool WaitForGalleryExposure(IRenderSurfaceHost host, Gtk.Window window)
    {
        var widget = (Gtk.Widget)host.PlatformView.View!;
        var hwnd = DesktopWindowHandle(window.Window.Handle);
        var scale = (int)GtkViewLayout.GetGtkToDeviceScale(widget);
        var timer = System.Diagnostics.Stopwatch.StartNew();
        do
        {
            Assert.IsTrue(widget.TranslateCoordinates(window, 0, 0, out var x, out var y));
            var center = new System.Drawing.Point((x + widget.AllocatedWidth / 2) * scale,
                (y + widget.AllocatedHeight / 2) * scale);
            if (ClientToScreen(hwnd, ref center) && GetAncestor(WindowFromPoint(center), 2 /* GA_ROOT */) == hwnd)
                return true;
            // Wait for an overlying window to clear without activating or raising
            // the test window. Never retry a capture based on its pixel hash.
            Pump();
            Thread.Sleep(10);
        } while (timer.ElapsedMilliseconds < 2000);
        return false;
    }

    private static partial long Snapshot(IRenderSurfaceHost host, Gtk.Window window)
    {
        if (!OperatingSystem.IsWindows()) return 0;
        var widget = (Gtk.Widget)host.PlatformView.View!;
        Assert.IsTrue(widget.TranslateCoordinates(window, 0, 0, out var x, out var y));
        var started = DateTimeOffset.UtcNow;
        var pointer = Capture(window.Window.Handle, x, y, widget.AllocatedWidth, widget.AllocatedHeight);
        var captured = DateTimeOffset.UtcNow;
        Assert.AreNotEqual(nint.Zero, pointer);
        using var pixels = new Gdk.Pixbuf(pointer);
        long hash = 17;
        for (var row = 0; row < pixels.Height; row += 4)
            for (var column = 0; column < pixels.Width * pixels.NChannels; column += 4)
                hash = unchecked(hash * 31 + Marshal.ReadByte(pixels.Pixels, row * pixels.Rowstride + column));
        Console.WriteLine($"Gallery window capture {started:O}..{captured:O} size={pixels.Width}x{pixels.Height} hash={hash}");
        return hash;
    }
    [DllImport("libgdk-3-0.dll", EntryPoint = "gdk_pixbuf_get_from_window", CallingConvention = CallingConvention.Cdecl)]
    static extern nint Capture(nint window, int x, int y, int width, int height);
    // The Win32-only presentation and popup probes use these imports.
    [DllImport("libgdk-3-0.dll", EntryPoint = "gdk_event_set_device", CallingConvention = CallingConvention.Cdecl)]
    static extern void SetDevice(nint pointer, nint device);
    [DllImport("libgtk-3-0.dll", EntryPoint = "gtk_main_do_event", CallingConvention = CallingConvention.Cdecl)]
    static extern void MainDoEvent(nint pointer);
}
