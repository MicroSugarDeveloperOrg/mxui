using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Native.Gtk;

// The host retains the subscription. The closure cannot keep a detached host alive.
internal sealed unsafe class RenderSignal
{
    private readonly Action render;
    private UIntPtr id;

    internal RenderSignal(IntPtr area, Action render)
    {
        this.render = render;
        id = Callbacks.Connect(area, "render", Pointer, new WeakReference<RenderSignal>(this));
        if (id == UIntPtr.Zero) throw new InvalidOperationException("Could not connect GLArea.render.");
    }

    internal void Disconnect(IntPtr area)
    {
        GtkThread.Check();
        if (area != IntPtr.Zero && id != UIntPtr.Zero && Abi.g_signal_handler_is_connected(area, id) != 0)
            Abi.g_signal_handler_disconnect(area, id);
        id = UIntPtr.Zero;
    }

#if NET7_0_OR_GREATER
    private static readonly IntPtr Pointer = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, int>)&OnRender;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#else
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int RenderCallback(IntPtr area, IntPtr context, IntPtr data);
    private static readonly RenderCallback Root = OnRender;
    private static readonly IntPtr Pointer = Marshal.GetFunctionPointerForDelegate(Root);
#endif
    private static int OnRender(IntPtr area, IntPtr context, IntPtr data)
    {
        try
        {
            var weak = (WeakReference<RenderSignal>)GCHandle.FromIntPtr(data).Target!;
            if (!weak.TryGetTarget(out var target) || target.id == UIntPtr.Zero) return 0;
            target.render();
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
        return 1;
    }
}
