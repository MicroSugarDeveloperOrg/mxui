using System.Runtime.InteropServices;
using MicroSugar.Mxui.Input;
using Message = MicroSugar.Mxui.PlatformInput.WindowsSubclass.Message;

namespace MicroSugar.Mxui.PlatformInput;

/// <summary>Windows 11 Snap uses HTMAXBUTTON on the top-level HWND. Child input HWNDs yield only the
/// actual maximize target. NC pointer messages still enter the ordinary control input pipeline once.</summary>
internal sealed class WindowsCaptionInteraction : IDisposable
{
    private const uint TouchDevice = 0x04, PenDevice = 0x08;
    private readonly nint _window;
    private readonly Func<Point, WindowCaptionTarget?> _hit;
    private readonly Hook _root;
    private readonly Dictionary<nint, Hook> _children = new();
    private WindowCaptionTarget? _hover, _pressed;
    private Point _point;
    private bool _disposed, _refreshing;
    internal WindowsCaptionInteraction(nint window, Func<Point, WindowCaptionTarget?> hit)
    {
        _window = window; _hit = hit; _root = new(this, window, false);
        try { Refresh(); } catch { Dispose(); throw; }
    }
    internal void Refresh()
    {
        if (_disposed || _refreshing) return;
        _refreshing = true;
        try
        {
            EnumChildWindows(_window, (child, _) =>
            {
                if (!_children.ContainsKey(child)) _children.Add(child, new(this, child, true));
                return true;
            }, 0);
        }
        finally { _refreshing = false; }
    }
    private Point Position(nint hwnd, nint packed, bool screen)
    {
        var value = unchecked((long)packed);
        var p = new NativePoint { X = unchecked((short)value), Y = unchecked((short)(value >> 16)) };
        if (!screen) ClientToScreen(hwnd, ref p);
        ScreenToClient(_window, ref p);
        var dpi = GetDpiForWindow(_window);
        var scale = (dpi == 0 ? 96 : dpi) / 96d;
        return new(p.X / scale, p.Y / scale);
    }
    private WindowCaptionTarget? Target(Point point, nint child = 0)
    {
        if (GetCurrentInputMessageSource(out var source) && (source.Device & (TouchDevice | PenDevice)) != 0) return null;
        var target = _hit(point);
        // USER may hit each ancestor HWND before reaching the top-level caption.
        // Let the target's containers yield too; unrelated siblings keep ordinary input.
        if (child != 0 && target?.InputWindow is nint input && input != 0 && IsWindow(input) &&
            child != input && !IsChild(input, child) && !IsChild(child, input)) return null;
        return target;
    }
    private void Hover(WindowCaptionTarget? target, Point point)
    {
        var old = _hover; _hover = target; _point = point;
        if (old is not null && !ReferenceEquals(old, target)) old.Pointer(PointerPhase.Exited, point);
        target?.Pointer(PointerPhase.Moved, point);
    }
    private void Cancel()
    {
        var pressed = _pressed; _pressed = null;
        try { pressed?.Pointer(PointerPhase.Cancelled, _point); Hover(null, _point); }
        finally { if (GetCapture() == _window) ReleaseCapture(); }
    }
    private bool Handle(ref Message message, bool child)
    {
        if (_disposed || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return false;
        var id = message.Msg;
        if (id == 0x84) // WM_NCHITTEST
        {
            var point = Position(message.HWnd, message.LParam, true);
            if (Target(point, child ? message.HWnd : 0) is not null)
            { message.Result = child ? -1 : 9; return true; } // HTTRANSPARENT / HTMAXBUTTON
        }
        if (child)
        {
            if (id == 0x200 && _pressed is null && _hover is not null)
                Hover(null, Position(message.HWnd, message.LParam, false));
            return false;
        }
        if (id == 0xA0 && message.WParam == 9) // WM_NCMOUSEMOVE: let DefWindowProc expose the system Snap flyout
        {
            var point = Position(message.HWnd, message.LParam, true);
            Hover(_pressed ?? Target(point), point);
            var tracking = new Tracking { Size = (uint)Marshal.SizeOf<Tracking>(), Flags = 0x12, Window = _window };
            TrackMouseEvent(ref tracking);
        }
        else if (id is 0xA1 or 0xA3 && message.WParam == 9) // NC down / double-click
        {
            var point = Position(message.HWnd, message.LParam, true);
            if (Target(point) is not { } target) return false;
            Cancel(); Hover(target, point); _pressed = target;
            SetCapture(_window);
            try { target.Pointer(PointerPhase.Pressed, point); }
            catch { Cancel(); throw; }
            message.Result = 0; return true; // no second native maximize activation
        }
        else if (id == 0x200 && _pressed is { } moving)
        { _point = Position(message.HWnd, message.LParam, false); moving.Pointer(PointerPhase.Moved, _point); message.Result = 0; return true; }
        else if (id is 0x202 or 0xA2 && _pressed is { } pressed)
        {
            _point = Position(message.HWnd, message.LParam, id == 0xA2); _pressed = null;
            try { pressed.Pointer(PointerPhase.Released, _point); }
            finally { if (GetCapture() == _window) ReleaseCapture(); }
            if (!_disposed) Hover(Target(_point), _point);
            message.Result = 0; return true;
        }
        else if (id is 0x1F or 0x215 || id == 6 && (message.WParam.ToInt64() & 0xFFFF) == 0)
        { if (_pressed is not null) Cancel(); else Hover(null, _point); }
        else if (id == 0x2A2 && _pressed is null) Hover(null, _point);
        return false;
    }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true;
        try { Cancel(); }
        finally
        {
            foreach (var hook in _children.Values.ToArray()) hook.Release();
            _children.Clear(); _root.Release();
        }
    }
    private sealed class Hook
    {
        private readonly WindowsCaptionInteraction _owner; private readonly bool _child;
        private readonly WindowsSubclass _subclass;
        internal Hook(WindowsCaptionInteraction owner, nint window, bool child)
        {
            _owner = owner;
            _child = child;
            _subclass = new(window, WndProc);
        }
        internal void Release() => _subclass.Dispose();
        private void WndProc(ref Message message)
        {
            if (message.Msg == 0x82)
            {
                try { message.Forward(); }
                finally { if (_child) _owner._children.Remove(message.HWnd); else _owner.Dispose(); }
                return;
            }
            if (_owner.Handle(ref message, _child)) return;
            message.Forward();
            if (message.Msg == 0x210 || !_child && message.Msg == 0x47) _owner.Refresh(); // child creation / top-level layout
        }
    }
    [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct MessageSource { public uint Device, Origin; }
    [StructLayout(LayoutKind.Sequential)] private struct Tracking { public uint Size, Flags; public nint Window; public uint HoverTime; }
    private delegate bool EnumChild(nint window, nint state);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(nint parent, EnumChild callback, nint state);
    [DllImport("user32.dll")] private static extern bool IsChild(nint parent, nint child);
    [DllImport("user32.dll")] private static extern bool IsWindow(nint window);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(nint window, ref NativePoint point);
    [DllImport("user32.dll")] private static extern bool ScreenToClient(nint window, ref NativePoint point);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint window);
    [DllImport("user32.dll")] private static extern bool TrackMouseEvent(ref Tracking tracking);
    [DllImport("user32.dll")] private static extern bool GetCurrentInputMessageSource(out MessageSource source);
    [DllImport("user32.dll")] private static extern nint SetCapture(nint window);
    [DllImport("user32.dll")] private static extern nint GetCapture();
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
}
