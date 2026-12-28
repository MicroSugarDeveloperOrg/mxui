using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK4;

/// <summary>Modeless focus hints for GTK4's X11 toplevels. Wayland only gets the
/// ordinary map request, whose focus policy belongs to the compositor.</summary>
internal sealed class Gtk4ActivationHints
{
    // The blocked window receives focus but not the input that normally
    // advances GDK's X11 user time. Present with a current timestamp.
    internal static uint ActivationTime(Gtk.Window window)
    {
        if (!OperatingSystem.IsLinux() || window.GetSurface() is not { } surface) return 0;
        var handle = surface.Handle.DangerousGetHandle();
        return IsInstanceOf(handle, X11SurfaceType()) != 0 ? GetServerTime(handle) : 0;
    }

    [DllImport("libgtk-4.so.1", EntryPoint = "gdk_x11_get_server_time")]
    private static extern uint GetServerTime(nint surface);

    private nuint _configuredWindow;
    private bool _restoreFocusProtocol;
    private bool _suppressedInput;
    private bool _suppressedUserTime;

    internal bool NeedsX11Hints(bool canActivate, bool showActivated)
        => OperatingSystem.IsLinux() && (!canActivate || !showActivated || _configuredWindow != 0);

    internal void Prepare(Gtk.Window window, bool canActivate, bool showActivated)
        => Apply(window, canActivate, showActivated);

    // A mapped window changes its input policy without changing its map timestamp
    // or requesting activation. On Wayland, neither X11 hint is applicable.
    internal void UpdateInputPolicy(Gtk.Window window, bool canActivate)
        => Apply(window, canActivate, null);

    private void Apply(Gtk.Window window, bool canActivate, bool? showActivated)
    {
        if (!NeedsX11Hints(canActivate, showActivated ?? true)) return;
        var surface = window.GetSurface();
        if (surface is null || IsInstanceOf(surface.Handle.DangerousGetHandle(), X11SurfaceType()) == 0) return;
        var surfaceHandle = surface.Handle.DangerousGetHandle();
        var xid = GetXid(surfaceHandle);
        var display = GetXDisplay(GetDisplay(surfaceHandle));
        if (xid == 0 || display == 0) return;
        if (_configuredWindow != xid)
        {
            _configuredWindow = xid;
            _restoreFocusProtocol = false;
            _suppressedInput = false;
            _suppressedUserTime = false;
        }

        if (showActivated is bool activateOnMap)
        {
            if (!canActivate || !activateOnMap)
            {
                SetUserTime(surfaceHandle, 0);
                _suppressedUserTime = true;
            }
            else if (_suppressedUserTime)
            {
                SetUserTime(surfaceHandle, GetUserTime(GetDisplay(surfaceHandle)));
                _suppressedUserTime = false;
            }
        }

        if (canActivate && !_suppressedInput) return;
        var hintsPointer = XGetWMHints(display, xid);
        try
        {
            var hints = hintsPointer != 0 ? Marshal.PtrToStructure<WmHints>(hintsPointer) : default;
            hints.Flags |= 1; // ICCCM InputHint
            hints.Input = canActivate ? 1 : 0;
            XSetWMHints(display, xid, ref hints);
            _suppressedInput = !canActivate;
        }
        finally { if (hintsPointer != 0) XFree(hintsPointer); }

        // GTK's default globally-active focus model still accepts WM_TAKE_FOCUS
        // with InputHint=false. Remove just that protocol for a no-activate window.
        if (XGetWMProtocols(display, xid, out var protocols, out var count) == 0) return;
        try
        {
            var focus = XInternAtom(display, "WM_TAKE_FOCUS", 0);
            var other = new List<nint>(count + 1);
            bool hasFocus = false;
            for (int index = 0; index < count; index++)
            {
                var protocol = Marshal.ReadIntPtr(protocols, index * IntPtr.Size);
                if (protocol == focus) hasFocus = true;
                else other.Add(protocol);
            }
            if (!canActivate && hasFocus)
            {
                _restoreFocusProtocol = true;
                XSetWMProtocols(display, xid, other.ToArray(), other.Count);
            }
            else if (canActivate && _restoreFocusProtocol && !hasFocus)
            {
                other.Add(focus);
                XSetWMProtocols(display, xid, other.ToArray(), other.Count);
                _restoreFocusProtocol = false;
            }
        }
        finally
        {
            if (protocols != 0) XFree(protocols);
            XFlush(display);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WmHints
    {
        public nint Flags;
        public int Input, InitialState;
        public nuint IconPixmap, IconWindow;
        public int IconX, IconY;
        public nuint IconMask, WindowGroup;
    }

    [DllImport("libgobject-2.0.so.0", EntryPoint = "g_type_check_instance_is_a")]
    private static extern int IsInstanceOf(nint instance, nuint type);
    [DllImport("libgtk-4.so.1", EntryPoint = "gdk_x11_surface_get_type")]
    private static extern nuint X11SurfaceType();
    [DllImport("libgtk-4.so.1", EntryPoint = "gdk_x11_surface_get_xid")]
    private static extern nuint GetXid(nint surface);
    [DllImport("libgtk-4.so.1", EntryPoint = "gdk_surface_get_display")]
    private static extern nint GetDisplay(nint surface);
    [DllImport("libgtk-4.so.1", EntryPoint = "gdk_x11_display_get_xdisplay")]
    private static extern nint GetXDisplay(nint display);
    [DllImport("libgtk-4.so.1", EntryPoint = "gdk_x11_surface_set_user_time")]
    private static extern void SetUserTime(nint surface, uint time);
    [DllImport("libgtk-4.so.1", EntryPoint = "gdk_x11_display_get_user_time")]
    private static extern uint GetUserTime(nint display);
    [DllImport("libX11.so.6")]
    private static extern nint XGetWMHints(nint display, nuint xid);
    [DllImport("libX11.so.6")]
    private static extern int XSetWMHints(nint display, nuint xid, ref WmHints hints);
    [DllImport("libX11.so.6")]
    private static extern int XGetWMProtocols(nint display, nuint xid, out nint protocols, out int count);
    [DllImport("libX11.so.6")]
    private static extern int XSetWMProtocols(nint display, nuint xid, nint[] protocols, int count);
    [DllImport("libX11.so.6")]
    private static extern nint XInternAtom(nint display, [MarshalAs(UnmanagedType.LPStr)] string name, int onlyIfExists);
    [DllImport("libX11.so.6")]
    private static extern int XFree(nint value);
    [DllImport("libX11.so.6")]
    private static extern int XFlush(nint display);
}
