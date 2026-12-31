using System.Runtime.InteropServices;
using System.Text;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.PlatformPreferences;

// GtkEditable.insert-text receives committed text, never the IM context's preedit.
// Intercept before the default handler so the editor only sees one insertion.
internal sealed unsafe class GtkInputCasing
{
    private readonly bool _gtk4;
    private bool _replacing;
    private UIntPtr _signal;
    private IntPtr _source;
    internal bool Assigning;
    internal bool Replaying { get; set; }
    internal CharacterCasing Mode;

    internal GtkInputCasing(bool gtk4) => _gtk4 = gtk4;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Insert(IntPtr source, byte* text, int length, int* position, IntPtr data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Destroy(IntPtr data, IntPtr closure);
    private static readonly Insert OnInsert = ConvertInput;
    private static readonly Destroy Release = static (data, _) => GCHandle.FromIntPtr(data).Free();
    private static readonly bool Windows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

    internal void Connect(IntPtr source)
    {
        var handle = GCHandle.Alloc(this, GCHandleType.Weak);
        try
        {
            _source = source;
            _signal = Windows
                ? ConnectWin(source, "insert-text", OnInsert, GCHandle.ToIntPtr(handle), Release, 0)
                : ConnectUnix(source, "insert-text", OnInsert, GCHandle.ToIntPtr(handle), Release, 0);
        }
        catch { handle.Free(); throw; }
    }

    internal void Disconnect()
    {
        if (_signal == UIntPtr.Zero) return;
        if (Windows) DisconnectWin(_source, _signal);
        else DisconnectUnix(_source, _signal);
        _signal = UIntPtr.Zero;
    }

    private static void ConvertInput(IntPtr source, byte* text, int length, int* position, IntPtr data)
    {
        if (GCHandle.FromIntPtr(data).Target is not GtkInputCasing state || state.Assigning ||
            state.Replaying || state._replacing || state.Mode == CharacterCasing.Normal || text == null) return;
        if (length < 0) { length = 0; while (text[length] != 0) length++; }
        var original = Encoding.UTF8.GetString(text, length);
        var converted = TextCasing.Convert(original, state.Mode);
        if (original == converted) return;
        var bytes = Encoding.UTF8.GetBytes(converted + "\0");
        state._replacing = true;
        try
        {
            fixed (byte* replacement = bytes)
            {
                if (state._gtk4)
                {
                    if (Windows) Insert4Win(source, replacement, bytes.Length - 1, position);
                    else Insert4(source, replacement, bytes.Length - 1, position);
                }
                else if (Windows) Insert3Win(source, replacement, bytes.Length - 1, position);
                else Insert3(source, replacement, bytes.Length - 1, position);
            }
            if (Windows) StopWin(source, "insert-text");
            else Stop(source, "insert-text");
        }
        finally { state._replacing = false; }
    }

    private const string GObject = "libgobject-2.0.so.0", GObjectWin = "libgobject-2.0-0.dll";
    [DllImport(GObject, EntryPoint = "g_signal_connect_data", CallingConvention = CallingConvention.Cdecl)]
    private static extern UIntPtr ConnectUnix(IntPtr source, string name, Insert callback, IntPtr data, Destroy release, int flags);
    [DllImport(GObjectWin, EntryPoint = "g_signal_connect_data", CallingConvention = CallingConvention.Cdecl)]
    private static extern UIntPtr ConnectWin(IntPtr source, string name, Insert callback, IntPtr data, Destroy release, int flags);
    [DllImport(GObject, EntryPoint = "g_signal_handler_disconnect", CallingConvention = CallingConvention.Cdecl)]
    private static extern void DisconnectUnix(IntPtr source, UIntPtr id);
    [DllImport(GObjectWin, EntryPoint = "g_signal_handler_disconnect", CallingConvention = CallingConvention.Cdecl)]
    private static extern void DisconnectWin(IntPtr source, UIntPtr id);
    [DllImport(GObject, EntryPoint = "g_signal_stop_emission_by_name", CallingConvention = CallingConvention.Cdecl)]
    private static extern void Stop(IntPtr source, string name);
    [DllImport(GObjectWin, EntryPoint = "g_signal_stop_emission_by_name", CallingConvention = CallingConvention.Cdecl)]
    private static extern void StopWin(IntPtr source, string name);
    [DllImport("libgtk-3.so.0", EntryPoint = "gtk_editable_insert_text", CallingConvention = CallingConvention.Cdecl)]
    private static extern void Insert3(IntPtr source, byte* text, int length, int* position);
    [DllImport("libgtk-4.so.1", EntryPoint = "gtk_editable_insert_text", CallingConvention = CallingConvention.Cdecl)]
    private static extern void Insert4(IntPtr source, byte* text, int length, int* position);
    [DllImport("libgtk-3-0.dll", EntryPoint = "gtk_editable_insert_text", CallingConvention = CallingConvention.Cdecl)]
    private static extern void Insert3Win(IntPtr source, byte* text, int length, int* position);
    [DllImport("libgtk-4-1.dll", EntryPoint = "gtk_editable_insert_text", CallingConvention = CallingConvention.Cdecl)]
    private static extern void Insert4Win(IntPtr source, byte* text, int length, int* position);
}
