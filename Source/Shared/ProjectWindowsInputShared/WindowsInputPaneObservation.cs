using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace MicroSugar.Mxui.Platform;

[StructLayout(LayoutKind.Sequential)]
internal struct InputPaneRect { public int Left, Top, Right, Bottom; }

internal sealed class WindowsInputPaneState
{
    internal bool? Visible { get; private set; }
    private Rect? _screen;
    internal void Clear() { Visible = null; _screen = null; }
    internal void Set(bool visible, InputPaneRect rect = default)
    {
        if (visible && (rect.Right < rect.Left || rect.Bottom < rect.Top)) { Clear(); return; }
        Visible = visible;
        _screen = visible ? new Rect(rect.Left, rect.Top, (double)rect.Right - rect.Left, (double)rect.Bottom - rect.Top) : Rect.Zero;
    }
    internal Rect? Project(Rect content, Point screenOrigin, double scale)
    {
        if (Visible is null || _screen is not { } screen || !double.IsFinite(scale) || scale <= 0 || !double.IsFinite(screenOrigin.X) || !double.IsFinite(screenOrigin.Y)) return null;
        if (Visible == false) return Rect.Zero;
        return WindowEnvironmentSnapshot.Intersect(content, new Rect((screen.X - screenOrigin.X) / scale,
            (screen.Y - screenOrigin.Y) / scale, screen.Width / scale, screen.Height / scale));
    }
}

[GeneratedComInterface, Guid("226C537B-1E76-4D9E-A760-33DB29922F18")]
internal partial interface IWindowsInputPaneCallback
{
    [PreserveSig] int Showing(in InputPaneRect rect, int ensureFocusedElementInView);
    [PreserveSig] int Hiding(int ensureFocusedElementInView);
}

[GeneratedComClass]
internal sealed partial class WindowsInputPaneCallback(WindowsInputPaneObservation owner, long generation) : IWindowsInputPaneCallback
{
    private readonly WeakReference<WindowsInputPaneObservation> _owner = new(owner);
    public int Showing(in InputPaneRect rect, int ensureFocusedElementInView)
    { if (_owner.TryGetTarget(out var target)) target.Publish(true, rect, generation); return 0; }
    public int Hiding(int ensureFocusedElementInView)
    { if (_owner.TryGetTarget(out var target)) target.Publish(false, default, generation); return 0; }
}

/// <summary>Window-owned observation lease. All native resources are released on the UI thread.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed unsafe partial class WindowsInputPaneObservation : IDisposable
{
    private readonly IWindow _window;
    private readonly Func<nint> _getHwnd;
    private nint _hwnd;
    private long _generation;
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private Action? _invalidated;
    private nint _pane, _callback;
    private uint _cookie;
    private bool _subscribed, _initialized, _disposed, _accepting, _attempted;
    // COM calls of this thread dispatch window messages while they wait: the window may be closed, recreated or
    // activated inside any of them. The objects in use stay alive until the outermost call has returned.
    private int _calls, _reads;
    internal WindowsInputPaneState State { get; } = new();
    public WindowsInputPaneObservation(IWindow window, nint hwnd, Action invalidated)
        : this(window, () => hwnd, invalidated) { }
    public WindowsInputPaneObservation(IWindow window, Func<nint> getHwnd, Action invalidated)
    {
        _window = window; _getHwnd = getHwnd; _hwnd = getHwnd(); _invalidated = invalidated;
        window.LocationChanged += Changed; window.SizeChanged += Changed; window.CurrentDisplayChanged += Changed;
        window.Activated += Activated; window.Deactivated += Deactivated;
    }
    public void Start()
    {
        if (_disposed || _attempted || _pane != 0 || _hwnd == 0 || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 14393)) return;
        _attempted = true; _calls++;
        try
        {
            var hr = CoInitializeEx(0, 2);
            _initialized = hr >= 0;
            if (hr < 0 && hr != unchecked((int)0x80010106)) return;
            var clsid = new Guid("D5120AA3-46BA-44C5-822D-CA8092C1FC72");
            var iid = new Guid("5752238B-24F0-495A-82F1-2FD593056796");
            nint pane = 0;
            hr = CoCreateInstance(&clsid, 0, 1, &iid, &pane);
            if (hr < 0 || pane == 0 || _disposed) { Release(pane); return; }
            Attach(pane);
            if (!_disposed && GetForegroundWindow() == _hwnd && State.Visible is null) ReadLocation();
        }
        catch (DllNotFoundException) { ReleaseNative(); }
        catch (EntryPointNotFoundException) { ReleaseNative(); }
        catch { ReleaseNative(); throw; }
        finally { if (_pane == 0) ReleaseApartment(); Leave(); }
    }
    // Transfers the pane reference before Advise, which may call back synchronously.
    internal void Attach(nint pane)
    {
        _pane = pane; _calls++; _accepting = true;
        try
        {
            _callback = (nint)ComInterfaceMarshaller<IWindowsInputPaneCallback>.ConvertToUnmanaged(new WindowsInputPaneCallback(this, _generation));
            uint cookie = 0;
            var advise = (delegate* unmanaged[Stdcall]<nint, nint, nint, uint*, int>)(*(nint**)_pane)[4];
            var hr = advise(_pane, _hwnd, _callback, &cookie);
            _cookie = cookie; _subscribed = hr >= 0 || cookie != 0;
            if (hr < 0) { State.Clear(); ReleaseNative(); }
        }
        finally { Leave(); }
    }
    private void Leave() { if (--_calls == 0 && _disposed) ReleaseAll(); }
    internal void Publish(bool visible, InputPaneRect rect, long generation)
    {
        if (_disposed || !_accepting || generation != _generation) return;
        if (Environment.CurrentManagedThreadId != _thread)
        { MxuiApplication.SharedApplication?.Dispatcher.Invoke(() => Publish(visible, rect, generation)); return; }
        _reads++; State.Set(visible, rect); Notify();
    }
    private void ReadLocation()
    {
        if (_pane == 0 || _disposed) return;
        InputPaneRect rect = default; int hr; var read = ++_reads;
        _calls++;
        try { hr = ((delegate* unmanaged[Stdcall]<nint, InputPaneRect*, int>)(*(nint**)_pane)[6])(_pane, &rect); }
        finally { Leave(); }
        // Whatever happened during the call is newer than its answer.
        if (_disposed || read != _reads) return;
        if (hr < 0 || rect.Right < rect.Left || rect.Bottom < rect.Top) State.Clear();
        else State.Set(rect.Right > rect.Left && rect.Bottom > rect.Top, rect);
    }
    private void Changed(object? sender, EventArgs args) => Notify();
    private void Activated(object? sender, EventArgs args) { EnsureWindow(); ReadLocation(); Notify(); }
    private void Deactivated(object? sender, EventArgs args) { _reads++; State.Clear(); Notify(); }
    private void Notify()
    {
        if (_disposed) return;
        try { _invalidated?.Invoke(); }
        catch (Exception error) { try { System.Diagnostics.Trace.TraceError(error.ToString()); } catch { } }
    }
    public WindowEnvironmentSnapshot Read(double contentTopInset = 0)
    {
        EnsureWindow();
        var content = new Rect(0, 0, Math.Max(0, _window.ClientWidth), Math.Max(0, _window.ClientHeight));
        Rect? pane = null; bool? visible = null;
        if (!_disposed && _pane != 0 && GetForegroundWindow() == _hwnd)
        {
            visible = State.Visible;
            if (visible == false) return new(contentBounds: content, inputPaneOcclusion: Rect.Zero, isInputPaneVisible: false);
            NativePoint origin = default;
            if (ClientToScreen(_hwnd, &origin) != 0)
            {
                var dpi = GetDpiForWindow(_hwnd);
                if (dpi != 0) { var scale = dpi / 96d; pane = State.Project(content, new Point(origin.X, origin.Y + contentTopInset * scale), scale); }
            }
        }
        return new(contentBounds: content, inputPaneOcclusion: pane, isInputPaneVisible: visible);
    }
    private void ReleaseNative()
    {
        _accepting = false; _generation++;
        var pane = _pane; _pane = 0;
        var callback = _callback; _callback = 0;
        var subscribed = _subscribed; _subscribed = false;
        try { if (pane != 0 && subscribed) ((delegate* unmanaged[Stdcall]<nint, uint, int>)(*(nint**)pane)[5])(pane, _cookie); }
        finally
        {
            try { if (callback != 0) ComInterfaceMarshaller<IWindowsInputPaneCallback>.Free((void*)callback); }
            finally { Release(pane); }
        }
    }
    private static void Release(nint value)
    { if (value != 0) ((delegate* unmanaged[Stdcall]<nint, uint>)(*(nint**)value)[2])(value); }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; _invalidated = null; State.Clear();
        _window.LocationChanged -= Changed; _window.SizeChanged -= Changed; _window.CurrentDisplayChanged -= Changed;
        _window.Activated -= Activated; _window.Deactivated -= Deactivated;
        ReleaseAll();
    }
    private void ReleaseApartment() { if (_initialized) { _initialized = false; CoUninitialize(); } }
    private void ReleaseAll()
    {
        if (_calls != 0) return; // Leave() of the outermost call releases a disposed observation.
        _calls++;
        try { ReleaseNative(); } finally { _calls--; ReleaseApartment(); }
    }
    private void EnsureWindow()
    {
        if (_disposed || _calls != 0) return;
        var hwnd = _getHwnd();
        if (hwnd == _hwnd) return;
        ReleaseAll(); State.Clear();
        if (_disposed) return;
        _hwnd = hwnd; _attempted = false; Start();
    }
    [StructLayout(LayoutKind.Sequential)] private struct NativePoint { internal int X, Y; }
    [LibraryImport("ole32.dll")] private static partial int CoInitializeEx(nint reserved, uint mode);
    [LibraryImport("ole32.dll")] private static partial void CoUninitialize();
    [LibraryImport("ole32.dll")] private static partial int CoCreateInstance(Guid* clsid, nint outer, uint context, Guid* iid, nint* instance);
    [LibraryImport("user32.dll")] private static partial nint GetForegroundWindow();
    [LibraryImport("user32.dll")] private static partial int ClientToScreen(nint hwnd, NativePoint* point);
    [LibraryImport("user32.dll")] private static partial uint GetDpiForWindow(nint hwnd);
}
