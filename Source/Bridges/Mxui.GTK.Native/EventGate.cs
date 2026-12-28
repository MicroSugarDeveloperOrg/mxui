using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Native.Gdk;

// GTK3 owns one GDK event handler, gtk_main_do_event. Intercept only while
// blocked windows exist, and put the native entry point back afterwards.
internal static unsafe class EventGate
{
    private static Func<IntPtr, EventType, bool>? _filter;
    private static readonly IntPtr GtkDispatch = ResolveGtkDispatch();

    internal static void SetFilter(Func<IntPtr, EventType, bool>? filter)
    {
        GtkThread.Check();
        _filter = filter;
        Abi.gdk_event_handler_set(filter is null ? GtkDispatch : DispatchPointer, IntPtr.Zero, IntPtr.Zero);
    }

    private static IntPtr ResolveGtkDispatch()
    {
        // GTK is already loaded and remains loaded throughout the application.
        var library = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "libgtk-3-0.dll" : "libgtk-3.so.0";
        fixed (byte* name = Utf8.Terminated(library))
        fixed (byte* symbol = Utf8.Terminated("gtk_main_do_event"))
        {
            var module = Abi.g_module_open((IntPtr)name, 0);
            if (module == IntPtr.Zero) throw new DllNotFoundException(library);
            try
            {
                IntPtr address;
                if (Abi.g_module_symbol(module, (IntPtr)symbol, (IntPtr)(&address)) == 0)
                    throw new EntryPointNotFoundException("gtk_main_do_event");
                return address;
            }
            finally { Abi.g_module_close(module); }
        }
    }

#if NET7_0_OR_GREATER
    private static readonly IntPtr DispatchPointer = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&Dispatch;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#else
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void EventHandler(IntPtr input, IntPtr data);
    private static readonly EventHandler Root = Dispatch;
    private static readonly IntPtr DispatchPointer = Marshal.GetFunctionPointerForDelegate(Root);
#endif
    private static void Dispatch(IntPtr input, IntPtr data)
    {
        try
        {
            var type = (EventType)Abi.gdk_event_get_event_type(input);
            if (type is >= EventType.Motion and <= EventType.Leave or EventType.Scroll
                or >= EventType.TouchBegin and <= EventType.PadGroupMode or EventType.ProximityIn or EventType.ProximityOut)
            {
                var widget = Abi.gtk_get_event_widget(input);
                if (widget != IntPtr.Zero && _filter?.Invoke(Abi.gtk_widget_get_toplevel(widget), type) == true)
                    return;
            }
            Abi.gtk_main_do_event(input);
        }
        catch (Exception error) { System.Diagnostics.Trace.TraceError(error.ToString()); }
    }
}
