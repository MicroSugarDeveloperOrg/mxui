using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Native.Gtk;

// GTK's get_accessible vfunc returns a borrowed reference owned by the surface.
// Do not keep the surface or its scene alive through the native instance.
internal sealed unsafe class SurfaceWidget : Widget
{
    private static readonly Dictionary<IntPtr, WeakReference<SurfaceWidget>> Instances = new();
    private static UIntPtr softwareType, glType;
    internal Func<IntPtr>? Accessible;

    internal SurfaceWidget(bool gl) : base(CreateArea(gl), NativeOwnership.Transfer)
    {
        Instances.Add(Handle, new WeakReference<SurfaceWidget>(this));
    }

    internal void Detach()
    {
        Accessible = null;
        Instances.Remove(Handle);
    }

    internal override void BeforeRelease(IntPtr owned)
    {
        Accessible = null;
        Instances.Remove(owned);
    }

    private static IntPtr CreateArea(bool gl)
    {
        GtkThread.Check();
        ref var type = ref (gl ? ref glType : ref softwareType);
        if (type == UIntPtr.Zero)
        {
            var parent = gl ? Abi.gtk_gl_area_get_type() : Abi.gtk_drawing_area_get_type();
            UIntPtr* query = stackalloc UIntPtr[4];
            Abi.g_type_query(parent, (IntPtr)query);
            var sizes = (uint*)(query + 2);
            fixed (byte* name = Utf8.Terminated(gl ? "MxuiGtk3GLArea" : "MxuiGtk3DrawingArea"))
                type = Abi.g_type_register_static_simple(parent, (IntPtr)name, sizes[0], ClassPointer, sizes[1], IntPtr.Zero, 0);
            if (type == UIntPtr.Zero) throw new InvalidOperationException("GTK3 surface registration failed.");
        }
        return Abi.g_object_new_with_properties(type, 0, IntPtr.Zero, IntPtr.Zero);
    }

#if NET7_0_OR_GREATER
    private static readonly IntPtr ClassPointer = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&Initialize;
    private static readonly IntPtr AccessPointer = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr>)&GetAccessible;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#else
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void InitializeClass(IntPtr klass, IntPtr data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr Access(IntPtr widget);
    private static readonly InitializeClass ClassRoot = Initialize;
    private static readonly Access AccessRoot = GetAccessible;
    private static readonly IntPtr ClassPointer = Marshal.GetFunctionPointerForDelegate(ClassRoot);
    private static readonly IntPtr AccessPointer = Marshal.GetFunctionPointerForDelegate(AccessRoot);
#endif
    private static void Initialize(IntPtr klass, IntPtr data) => ((IntPtr*)klass)[86] = AccessPointer;

#if NET7_0_OR_GREATER
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#endif
    private static IntPtr GetAccessible(IntPtr widget)
    {
        try
        {
            if (Instances.TryGetValue(widget, out var weak) && weak.TryGetTarget(out var view))
                return view.Accessible?.Invoke() ?? IntPtr.Zero;
        }
        catch (Exception ex) { System.Diagnostics.Trace.TraceError(ex.ToString()); }
        return IntPtr.Zero;
    }
}
