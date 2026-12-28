using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.WinUI;

internal sealed unsafe class WinUIApplicationStateSource : ApplicationStateSourceBase
{
    nint _window;
    GCHandle _handle;
    long _version;
    public override ApplicationStateCapabilities Capabilities => ApplicationStateCapabilities.Activity;
    protected override void StartCore(long version) { _version = version; Bind(); PublishCurrent(); }
    internal void Attach(nint window) { Unbind(); _window = window; Bind(); if (IsCurrent(_version)) PublishCurrent(); }
    void Bind()
    {
        if (_window == 0 || !IsCurrent(_version) || _handle.IsAllocated) return;
        _handle = GCHandle.Alloc(this);
        if (!SetWindowSubclass(_window, &WindowProc, (nuint)GCHandle.ToIntPtr(_handle), GCHandle.ToIntPtr(_handle)))
        { _handle.Free(); throw new InvalidOperationException("Cannot observe WinUI application activation."); }
    }
    void PublishCurrent()
    {
        var window = GetForegroundWindow(); GetWindowThreadProcessId(window, out var process);
        Publish(_version, new(activity: window != 0 && process == Environment.ProcessId ? ApplicationActivity.Active : ApplicationActivity.Inactive));
    }
    void Unbind()
    {
        if (!_handle.IsAllocated) return;
        RemoveWindowSubclass(_window, &WindowProc, (nuint)GCHandle.ToIntPtr(_handle)); _handle.Free();
    }
    protected override void StopCore() { Unbind(); _window = 0; }
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    static nint WindowProc(nint hwnd, uint message, nuint wParam, nint lParam, nuint id, nint data)
    {
        var owner = (WinUIApplicationStateSource)GCHandle.FromIntPtr(data).Target!;
        try
        {
            if (message == 0x001C) owner.Publish(owner._version, new(activity: wParam != 0 ? ApplicationActivity.Active : ApplicationActivity.Inactive));
            if (message == 0x0082) { owner.Unbind(); owner._window = 0; }
        }
        catch (Exception error) { try { owner.OnCallbackError(error); } catch { } }
        return DefSubclassProc(hwnd, message, wParam, lParam);
    }
    [DllImport("comctl32.dll")][return: MarshalAs(UnmanagedType.Bool)]
    static extern bool SetWindowSubclass(nint hwnd, delegate* unmanaged[Stdcall]<nint, uint, nuint, nint, nuint, nint, nint> callback, nuint id, nint data);
    [DllImport("comctl32.dll")][return: MarshalAs(UnmanagedType.Bool)]
    static extern bool RemoveWindowSubclass(nint hwnd, delegate* unmanaged[Stdcall]<nint, uint, nuint, nint, nuint, nint, nint> callback, nuint id);
    [DllImport("comctl32.dll")] static extern nint DefSubclassProc(nint hwnd, uint message, nuint wParam, nint lParam);
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint hwnd, out uint process);
}
