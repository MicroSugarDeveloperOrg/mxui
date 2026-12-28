using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Native.Gtk;

// An overlay slot has a viewport-sized requisition even if its child is much larger.
// GTK3 has no signal for overriding the two preferred-size vfuncs.
internal static unsafe class ClipFixed
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Query
    {
        internal UIntPtr Type;
        internal IntPtr Name;
        internal uint ClassSize, InstanceSize;
    }

    private static UIntPtr clipType;
    private static int preferredHeight;

    internal static Widget Create()
    {
        GtkThread.Check();
        if (clipType == UIntPtr.Zero)
        {
            var parent = Abi.gtk_fixed_get_type();
            Query fixedInfo, baseInfo;
            Abi.g_type_query(parent, (IntPtr)(&fixedInfo));
            Abi.g_type_query(Abi.g_type_parent(Abi.gtk_widget_get_type()), (IntPtr)(&baseInfo));
            // GtkWidgetClass begins with GInitiallyUnownedClass and an aligned
            // guint activate_signal. Height and width are slots 21 and 23 (zero-based) after
            // the parent class (including the activate_signal slot).
            preferredHeight = checked((int)baseInfo.ClassSize + 21 * IntPtr.Size);
            if (baseInfo.ClassSize == 0 || preferredHeight + 3 * IntPtr.Size > fixedInfo.ClassSize)
                throw new NotSupportedException("Invalid GTK3 class layout.");
            fixed (byte* name = Utf8.Terminated("MxuiGtk3ClipFixed"))
                clipType = Abi.g_type_register_static_simple(parent, (IntPtr)name, fixedInfo.ClassSize,
                    InitPointer, fixedInfo.InstanceSize, IntPtr.Zero, 0);
            if (clipType == UIntPtr.Zero) throw new InvalidOperationException("GTK3 clip registration failed.");
        }
        return Widget.FromHandle(Abi.g_object_new_with_properties(clipType, 0, IntPtr.Zero, IntPtr.Zero), NativeOwnership.Transfer);
    }

#if NET7_0_OR_GREATER
    private static readonly IntPtr InitPointer = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&Initialize;
    private static readonly IntPtr MeasurePointer = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, int*, int*, void>)&Measure;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#else
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Init(IntPtr klass, IntPtr data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Preferred(IntPtr widget, int* minimum, int* natural);
    private static readonly Init InitRoot = Initialize;
    private static readonly Preferred MeasureRoot = Measure;
    private static readonly IntPtr InitPointer = Marshal.GetFunctionPointerForDelegate(InitRoot);
    private static readonly IntPtr MeasurePointer = Marshal.GetFunctionPointerForDelegate(MeasureRoot);
#endif
    private static void Initialize(IntPtr klass, IntPtr data)
    {
        Marshal.WriteIntPtr(klass, preferredHeight, MeasurePointer);
        Marshal.WriteIntPtr(klass, preferredHeight + 2 * IntPtr.Size, MeasurePointer);
    }

#if NET7_0_OR_GREATER
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#endif
    private static void Measure(IntPtr widget, int* minimum, int* natural)
    {
        if (minimum != null) *minimum = 0;
        if (natural != null) *natural = 0;
    }
}
