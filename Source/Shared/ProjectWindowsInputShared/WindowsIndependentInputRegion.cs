using System.ComponentModel;
using System.Runtime.InteropServices;
using Message = MicroSugar.Mxui.PlatformInput.WindowsSubclass.Message;

namespace MicroSugar.Mxui.PlatformInput;

/// <summary>USER input geometry and explicit presentation have separate HWNDs. One
/// SetWindowRgn publishes the input mask for mouse, touch and pen. The owned
/// HWND is permanently input-transparent. No cursor polling or framebuffer reads.</summary>
internal sealed class WindowsIndependentInputRegion : IDisposable
{
    private readonly WindowsSubclass _input;
    private PresentationHost _presentation;
    private readonly bool _softwarePresentation;
    private nint _originalRegion;
    private WindowInputRegion? _region, _shapeRegion;
    private WindowShape? _shape;
    private NativeRect _client, _window;
    private NativePoint _origin;
    private bool _whole, _disposed, _updating, _visible, _dirty = true;
    private nint Handle => _input.Handle;
    internal nint PresentationWindow => _presentation.Handle;
    internal event Action? GeometryChanged;

    internal WindowsIndependentInputRegion(nint window, bool softwarePresentation = false)
    {
        if (window == 0) throw new ArgumentOutOfRangeException(nameof(window));
        _softwarePresentation = softwarePresentation;
        _originalRegion = NewRegion();
        if (GetWindowRgn(window, _originalRegion) == 0) { DeleteObject(_originalRegion); _originalRegion = 0; }
        try { _presentation = new PresentationHost(window, softwarePresentation); _input = new(window, WndProc); }
        catch
        {
            _presentation?.DestroyHandle();
            if (_originalRegion != 0) DeleteObject(_originalRegion);
            throw;
        }
    }

    internal void Configure(WindowInputRegion? region, bool whole, WindowShape? shape = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _dirty |= !ReferenceEquals(region, _region) || _whole != whole || !ReferenceEquals(shape, _shape);
        _region = region; _whole = whole;
        if (!ReferenceEquals(shape, _shape))
        {
            _shape = shape;
            _shapeRegion = shape is null ? null : new WindowInputRegion(shape.Primitives.ToArray());
        }
        if (whole)
        {
            var capture = GetCapture();
            if (capture == Handle || capture != 0 && IsChild(Handle, capture)) ReleaseCapture();
        }
        Refresh();
    }
    internal void RecreatePresentation()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (Handle == 0) throw new InvalidOperationException("The input window is no longer available.");
        var old = _presentation;
        var next = new PresentationHost(Handle, _softwarePresentation);
        _presentation = next; _client = default; _window = default; _origin = default; _visible = false; _dirty = true;
        try { Refresh(); }
        catch { _presentation = old; next.DestroyHandle(); _dirty = true; throw; }
        old.DestroyHandle();
    }

    internal void Refresh()
    {
        if (_disposed || _updating || Handle == 0) return;
        _updating = true;
        try
        {
            if (!GetClientRect(Handle, out var client) || !GetWindowRect(Handle, out var window)) return;
            var origin = new NativePoint();
            if (!ClientToScreen(Handle, ref origin)) return;
            var x = origin.X - window.Left; var y = origin.Y - window.Top;
            var changed = !client.Equals(_client) || !window.Equals(_window) || !origin.Equals(_origin);
            var maskChanged = !client.Equals(_client) ||
                window.Right - window.Left != _window.Right - _window.Left || window.Bottom - window.Top != _window.Bottom - _window.Top ||
                x != _origin.X - _window.Left || y != _origin.Y - _window.Top;
            if (_dirty || maskChanged)
            {
                var input = BuildInput(client, window, x, y);
                nint visual = 0;
                try
                {
                    visual = Build(_shapeRegion, client.Right, client.Bottom, 0, 0);
                    Publish(_presentation.Handle, ref visual); Publish(Handle, ref input);
                }
                finally { if (input != 0) DeleteObject(input); if (visual != 0) DeleteObject(visual); }
                _dirty = false;
            }
            var visible = IsWindowVisible(Handle) && !IsIconic(Handle) && client.Right > 0 && client.Bottom > 0;
            if (changed || visible != _visible)
            {
                if (!SetWindowPos(_presentation.Handle, 0, origin.X, origin.Y, client.Right, client.Bottom,
                    0x0004 | 0x0010 | 0x0200 | (visible ? 0x0040u : 0x0080u))) Fail();
                _visible = visible;
            }
            _client = client; _window = window; _origin = origin;
            if (maskChanged) GeometryChanged?.Invoke();
        }
        finally { _updating = false; }
    }

    private nint BuildInput(NativeRect client, NativeRect window, int x, int y)
    {
        if (_whole) return NewRegion();
        if (_region is null && _shapeRegion is null) return 0;
        var result = Build(_region ?? _shapeRegion, client.Right, client.Bottom, x, y);
        try
        {
            if (_region is not null && _shapeRegion is not null)
            {
                var shape = Build(_shapeRegion, client.Right, client.Bottom, x, y);
                try { Combine(result, shape, 1); } finally { DeleteObject(shape); }
            }
            if (_shapeRegion is null)
            {
                // InputRegion is client-only; preserve system caption and resize chrome.
                var chrome = NewRegion(0, 0, window.Right - window.Left, window.Bottom - window.Top);
                var content = NewRegion(x, y, x + client.Right, y + client.Bottom);
                try { Combine(chrome, content, 4); Combine(result, chrome, 2); }
                finally { DeleteObject(content); DeleteObject(chrome); }
            }
            var owned = result; result = 0; return owned;
        }
        finally { if (result != 0) DeleteObject(result); }
    }

    private static nint Build(WindowInputRegion? source, int width, int height, int x, int y)
    {
        if (source is null) return 0;
        var result = NewRegion();
        try
        {
            if (width > 0 && height > 0)
                foreach (var rect in source.GetRectangles(width, height))
                {
                    var part = NewRegion(x + (int)rect.X, y + (int)rect.Y, x + (int)rect.Right, y + (int)rect.Bottom);
                    try { Combine(result, part, 2); } finally { DeleteObject(part); }
                }
            var owned = result; result = 0; return owned;
        }
        finally { if (result != 0) DeleteObject(result); }
    }
    private static void Combine(nint target, nint source, int mode)
    { if (CombineRgn(target, target, source, mode) == 0) Fail(); }
    private static nint NewRegion(int left = 0, int top = 0, int right = 0, int bottom = 0)
    {
        var region = CreateRectRgn(left, top, right, bottom);
        if (region == 0) Fail();
        return region;
    }
    private static void Publish(nint window, ref nint region)
    {
        // USER takes ownership only on success; never give it a cached HRGN.
        if (SetWindowRgn(window, region, true) == 0) Fail();
        region = 0;
    }
    private static void Fail() => throw new Win32Exception(Marshal.GetLastWin32Error());

    private void WndProc(ref Message m)
    {
        m.Forward();
        if (m.Msg == 0x82) { Dispose(); return; }
        if (m.Msg is 0x47 or 0x18 or 0x2E0) Refresh(); // geometry, visibility, DPI
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        GeometryChanged = null;
        _presentation.DestroyHandle();
        if (Handle != 0)
        {
            if (SetWindowRgn(Handle, _originalRegion, true) != 0) _originalRegion = 0;
            _input.Dispose();
        }
        if (_originalRegion != 0) DeleteObject(_originalRegion);
        _originalRegion = 0;
    }

    private sealed class PresentationHost
    {
        private readonly WindowsSubclass _subclass;
        internal nint Handle => _subclass.Handle;

        internal PresentationHost(nint owner, bool software)
        {
            var exStyle = (software ? 0u : 0x00200000u) | 0x00080000 | 0x20 | 0x08000000 | 0x80;
            // WS_POPUP | WS_DISABLED: visual-only for every pointer type.
            var window = CreateWindowExW(exStyle, "STATIC", software ? "Mxui software presentation" : "Mxui GPU presentation",
                0x88000000, 0, 0, 0, 0, owner, 0, 0, 0);
            if (window == 0) Fail();
            try { _subclass = new(window, WndProc); }
            catch { DestroyWindow(window); throw; }
        }

        internal void DestroyHandle()
        {
            if (Handle != 0 && !DestroyWindow(Handle)) Fail();
        }

        private static void WndProc(ref Message m)
        {
            if (m.Msg == 0x21) { m.Result = 3; return; } // MA_NOACTIVATE
            if (m.Msg == 0x14) { m.Result = 1; return; } // Explicit presenter owns pixels.
            if (m.Msg == 0x0F) { ValidateRect(m.HWnd, 0); return; } // WM_PAINT
            m.Forward();
        }
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern nint CreateWindowExW(uint exStyle, string className, string title, uint style, int x, int y,
        int width, int height, nint owner, nint menu, nint instance, nint parameter);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool DestroyWindow(nint window);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool ValidateRect(nint window, nint rectangle);
    [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern int GetWindowRgn(nint window, nint region);
    [DllImport("user32.dll", SetLastError = true)] private static extern int SetWindowRgn(nint window, nint region, [MarshalAs(UnmanagedType.Bool)] bool redraw);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetWindowRect(nint window, out NativeRect rect);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool ClientToScreen(nint window, ref NativePoint point);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetClientRect(nint window, out NativeRect rect);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] private static extern nint GetCapture();
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsChild(nint parent, nint child);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern nint CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern int CombineRgn(nint result, nint a, nint b, int mode);
    [DllImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool DeleteObject(nint region);
}
