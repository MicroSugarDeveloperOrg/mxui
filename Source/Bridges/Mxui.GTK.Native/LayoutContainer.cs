using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Native.Gtk;

// GTK owns the children between set_parent and unparent. Keep ordering available
// during destroy even if the managed layout wrapper has already been released.
internal sealed unsafe class LayoutContainer
{
    private static readonly Dictionary<IntPtr, LayoutContainer> Live = new();
    private static UIntPtr type;
    private static int start;
    private readonly List<IntPtr> children = new();
    internal IReadOnlyList<IntPtr> Children => children;
    internal Action<IntPtr>? Removed;
    internal static LayoutContainer For(IntPtr widget) => Live[widget];

    internal static IntPtr Create()
    {
        GtkThread.Initialize();
        if (type == UIntPtr.Zero)
        {
            UIntPtr* query = stackalloc UIntPtr[4];
            uint* sizes = (uint*)(query + 2);
            Abi.g_type_query(Abi.gtk_widget_get_type(), (IntPtr)query);
            start = checked((int)sizes[0]);
            var parent = Abi.gtk_container_get_type();
            Abi.g_type_query(parent, (IntPtr)query);
            if (start == 0 || start + 4 * IntPtr.Size > sizes[0])
                throw new NotSupportedException("Invalid GtkContainerClass layout.");
            fixed (byte* name = Utf8.Terminated("MxuiGtk3Layout"))
                type = Abi.g_type_register_static_simple(parent, (IntPtr)name, sizes[0], InitPtr, sizes[1], IntPtr.Zero, 0);
            if (type == UIntPtr.Zero) throw new InvalidOperationException("GTK3 layout registration failed.");
        }
        var widget = Abi.g_object_new_with_properties(type, 0, IntPtr.Zero, IntPtr.Zero);
        if (widget == IntPtr.Zero) throw new InvalidOperationException("GTK3 layout creation failed.");
        Abi.gtk_widget_set_has_window(widget, 0);
        Live.Add(widget, new LayoutContainer());
        // GtkWidget::destroy runs its class closure in the cleanup phase, after
        // after-handlers. Keep forall/remove available until GObject disposal.
        Abi.g_object_weak_ref(widget, ReleasePtr, IntPtr.Zero);
        return widget;
    }

    internal void Move(IntPtr child, int index)
    {
        if (children.Remove(child)) children.Insert(Math.Max(0, Math.Min(index, children.Count)), child);
    }

    private static void Report(Exception error) => System.Diagnostics.Trace.TraceError(error.ToString());

#if NET7_0_OR_GREATER
    private static readonly IntPtr ReleasePtr = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&Release;
    private static readonly IntPtr InitPtr = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&Init;
    private static readonly IntPtr AddPtr = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&Add;
    private static readonly IntPtr RemovePtr = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&Remove;
    private static readonly IntPtr AllPtr = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, int, IntPtr, IntPtr, void>)&All;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#else
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Pair(IntPtr a, IntPtr b);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Visit(IntPtr widget, int internals, IntPtr callback, IntPtr data);
    private static readonly Pair ReleaseRoot = Release, InitRoot = Init, AddRoot = Add, RemoveRoot = Remove;
    private static readonly Visit AllRoot = All;
    private static readonly IntPtr ReleasePtr = Marshal.GetFunctionPointerForDelegate(ReleaseRoot);
    private static readonly IntPtr InitPtr = Marshal.GetFunctionPointerForDelegate(InitRoot);
    private static readonly IntPtr AddPtr = Marshal.GetFunctionPointerForDelegate(AddRoot);
    private static readonly IntPtr RemovePtr = Marshal.GetFunctionPointerForDelegate(RemoveRoot);
    private static readonly IntPtr AllPtr = Marshal.GetFunctionPointerForDelegate(AllRoot);
#endif
    private static void Release(IntPtr data, IntPtr widget) => Live.Remove(widget);

#if NET7_0_OR_GREATER
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#endif
    private static void Init(IntPtr klass, IntPtr data)
    {
        Marshal.WriteIntPtr(klass, start, AddPtr);
        Marshal.WriteIntPtr(klass, start + IntPtr.Size, RemovePtr);
        Marshal.WriteIntPtr(klass, start + 3 * IntPtr.Size, AllPtr);
    }

#if NET7_0_OR_GREATER
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#endif
    private static void Add(IntPtr widget, IntPtr child)
    {
        try
        {
            For(widget).children.Add(child);
            Abi.gtk_widget_set_parent(child, widget);
            Abi.gtk_widget_show_all(child);
            Abi.gtk_widget_queue_resize(widget);
        }
        catch (Exception error) { Report(error); }
    }

#if NET7_0_OR_GREATER
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#endif
    private static void Remove(IntPtr widget, IntPtr child)
    {
        try
        {
            if (!Live.TryGetValue(widget, out var state) || !state.children.Remove(child)) return;
            state.Removed?.Invoke(child);
            Abi.gtk_widget_unparent(child);
            Abi.gtk_widget_queue_resize(widget);
        }
        catch (Exception error) { Report(error); }
    }

#if NET7_0_OR_GREATER
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#endif
    private static void All(IntPtr widget, int internals, IntPtr callback, IntPtr data)
    {
        try
        {
            if (!Live.TryGetValue(widget, out var state)) return;
            var visit = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)callback;
            var snapshot = state.children.ToArray();
            foreach (var child in snapshot) Abi.g_object_ref(child);
            try
            {
                foreach (var child in snapshot)
                    if (Abi.gtk_widget_get_parent(child) == widget) visit(child, data);
            }
            finally { foreach (var child in snapshot) Abi.g_object_unref(child); }
        }
        catch (Exception error) { Report(error); }
    }
}
