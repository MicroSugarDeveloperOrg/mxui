using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Native.WebKit;

internal sealed unsafe class WebSignals : IDisposable
{
    private readonly WebView view;
    private readonly Action<int> changed;
    private readonly Func<int, string?, IntPtr, bool> failed;
    private readonly Func<IntPtr, int, bool> policy;
    private readonly Action notify;
    private readonly Action<Exception> error;
    private readonly UIntPtr[] connections = new UIntPtr[4];

    internal WebSignals(WebView view, Action<int> changed, Func<int, string?, IntPtr, bool> failed,
        Func<IntPtr, int, bool> policy, Action notify, Action<Exception> error)
    {
        this.view = view;
        this.changed = changed;
        this.failed = failed;
        this.policy = policy;
        this.notify = notify;
        this.error = error;
        try
        {
            connections[0] = Bind("load-changed", Changed);
            connections[1] = Bind("load-failed", Failed);
            connections[2] = Bind("decide-policy", Policy);
            connections[3] = Bind("notify", Notify);
        }
        catch { Dispose(); throw; }
    }

    private UIntPtr Bind(string signal, IntPtr callback)
    {
        var id = Callbacks.Connect(view.Handle, signal, callback, new WeakReference<WebSignals>(this));
        if (id == UIntPtr.Zero) throw new InvalidOperationException("Failed to connect " + signal);
        return id;
    }

    public void Dispose()
    {
        for (int i = 0; i < connections.Length; ++i)
        {
            view.Disconnect(connections[i]);
            connections[i] = UIntPtr.Zero;
        }
    }

    private static WebSignals? Target(IntPtr data) =>
        ((WeakReference<WebSignals>)GCHandle.FromIntPtr(data).Target!).TryGetTarget(out var target) ? target : null;

    private void Report(Exception ex)
    {
        try { error(ex); }
        catch (Exception nested) { System.Diagnostics.Debug.WriteLine(nested); }
    }

#if NET7_0_OR_GREATER
    private static readonly IntPtr Changed = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, int, IntPtr, void>)&OnChanged;
#else
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void ChangedCallback(IntPtr source, int stage, IntPtr data);
    private static readonly ChangedCallback ChangedRoot = OnChanged;
    private static readonly IntPtr Changed = Marshal.GetFunctionPointerForDelegate(ChangedRoot);
#endif
#if NET7_0_OR_GREATER
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#endif
    private static void OnChanged(IntPtr source, int stage, IntPtr data)
    {
        var s = Target(data);
        if (s == null) return;
        try { s.changed(stage); }
        catch (Exception ex) { s.Report(ex); }
    }

#if NET7_0_OR_GREATER
    private static readonly IntPtr Failed = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, int, IntPtr, IntPtr, IntPtr, int>)&OnFailed;
#else
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int FailedCallback(IntPtr source, int stage, IntPtr uri, IntPtr err, IntPtr data);
    private static readonly FailedCallback FailedRoot = OnFailed;
    private static readonly IntPtr Failed = Marshal.GetFunctionPointerForDelegate(FailedRoot);
#endif
#if NET7_0_OR_GREATER
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#endif
    private static int OnFailed(IntPtr source, int stage, IntPtr uri, IntPtr err, IntPtr data)
    {
        var s = Target(data);
        if (s == null) return 0;
        try { return s.failed(stage, Utf8.Read(uri), err) ? 1 : 0; }
        catch (Exception ex) { s.Report(ex); return 0; }
    }

#if NET7_0_OR_GREATER
    private static readonly IntPtr Policy = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int, IntPtr, int>)&OnPolicy;
#else
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int PolicyCallback(IntPtr source, IntPtr decision, int kind, IntPtr data);
    private static readonly PolicyCallback PolicyRoot = OnPolicy;
    private static readonly IntPtr Policy = Marshal.GetFunctionPointerForDelegate(PolicyRoot);
#endif
#if NET7_0_OR_GREATER
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#endif
    private static int OnPolicy(IntPtr source, IntPtr decision, int kind, IntPtr data)
    {
        var s = Target(data);
        if (s == null) return 0;
        try { return s.policy(decision, kind) ? 1 : 0; }
        catch (Exception ex) { s.Report(ex); return 0; }
    }

#if NET7_0_OR_GREATER
    private static readonly IntPtr Notify = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&OnNotify;
#else
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void NotifyCallback(IntPtr source, IntPtr property, IntPtr data);
    private static readonly NotifyCallback NotifyRoot = OnNotify;
    private static readonly IntPtr Notify = Marshal.GetFunctionPointerForDelegate(NotifyRoot);
#endif
#if NET7_0_OR_GREATER
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#endif
    private static void OnNotify(IntPtr source, IntPtr property, IntPtr data)
    {
        var s = Target(data);
        if (s == null) return;
        try { s.notify(); }
        catch (Exception ex) { s.Report(ex); }
    }
}
