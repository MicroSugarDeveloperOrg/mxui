using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Native.Gtk;

/// <summary>GTK3 popover anchored to an existing widget.</summary>
public sealed unsafe class Popover : Widget
{
    public Popover() : base(Create(() => Abi.gtk_popover_new(IntPtr.Zero)), NativeOwnership.Transfer) { }

    internal IntPtr Child => Abi.gtk_bin_get_child(Handle);
    internal void Remove(IntPtr child) => Abi.gtk_container_remove(Handle, child);
    internal void Add(IntPtr child) => Abi.gtk_container_add(Handle, child);
    internal IntPtr RelativeTo { set => Abi.gtk_popover_set_relative_to(Handle, value); }
    internal int Position { set => Abi.gtk_popover_set_position(Handle, value); }
    internal bool Modal { set => Abi.gtk_popover_set_modal(Handle, value ? 1 : 0); }
    internal void PointTo(int x, int y, int width, int height)
    {
        int* rect = stackalloc int[4] { x, y, width, height };
        Abi.gtk_popover_set_pointing_to(Handle, (IntPtr)rect);
    }
    internal void Resize(int width, int height)
    {
        var window = Abi.gtk_widget_get_window(Handle);
        if (window != IntPtr.Zero) Abi.gdk_window_resize(window, width, height);
    }
    internal void Popup() => Abi.gtk_popover_popup(Handle);
    internal void Popdown() => Abi.gtk_popover_popdown(Handle);
    internal void Hide() => Abi.gtk_widget_hide(Handle);
    internal void QueueDraw() => Abi.gtk_widget_queue_draw(Handle);
    internal UIntPtr OnDraw(Action drawn, Action<Exception> report) =>
        Callbacks.Connect(Handle, "draw", DrawPointer, new Callbacks.Operation((_, _) => drawn(), report), after: true);

#if NET7_0_OR_GREATER
    private static readonly IntPtr DrawPointer = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, int>)&Draw;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#else
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DrawCallback(IntPtr source, IntPtr context, IntPtr data);
    private static readonly DrawCallback Root = Draw;
    private static readonly IntPtr DrawPointer = Marshal.GetFunctionPointerForDelegate(Root);
#endif
    private static int Draw(IntPtr source, IntPtr context, IntPtr data)
    {
        ((Callbacks.Operation)GCHandle.FromIntPtr(data).Target!).Run(source, context);
        return 0;
    }

    internal override void BeforeRelease(IntPtr owned)
    {
        if (Abi.gtk_popover_get_relative_to(owned) == IntPtr.Zero) return;
        // A popover can be released from inside its own close signal. Detach
        // on the next GTK turn, retaining a separate lease until then.
        Abi.g_object_ref(owned);
        try
        {
            MainLoop.Idle(() =>
            {
                try { Abi.gtk_popover_set_relative_to(owned, IntPtr.Zero); }
                finally { Abi.g_object_unref(owned); }
                return false;
            });
        }
        catch { Abi.g_object_unref(owned); throw; }
    }
}
