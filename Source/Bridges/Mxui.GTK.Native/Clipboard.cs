using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Native;

// GtkClipboard is owned by its display. A data offer can outlive the initiating
// call and even the bridge. GTK calls clear exactly once when ownership changes.
internal sealed unsafe class Clipboard
{
    internal readonly IntPtr Handle;
    private Clipboard(IntPtr handle) => Handle = handle;

    private static IntPtr Atom(string name)
    {
        fixed (byte* p = Utf8.Terminated(name)) return Abi.gdk_atom_intern((IntPtr)p, 0);
    }

    internal static Clipboard? Get()
    {
        if (Abi.gdk_display_get_default() == IntPtr.Zero) return null;
        var handle = Abi.gtk_clipboard_get(Atom("CLIPBOARD"));
        return handle == IntPtr.Zero ? null : new Clipboard(handle);
    }

    internal UIntPtr Watch(Action changed) => Callbacks.ConnectWithArgument(Handle, "owner-change",
        new Callbacks.Operation((_, _) => changed(), ex => System.Diagnostics.Trace.TraceError(ex.ToString())));
    internal void Unwatch(UIntPtr id) => Abi.g_signal_handler_disconnect(Handle, id);

    internal void SetText(string value)
    {
        var bytes = Utf8.Terminated(value);
        fixed (byte* p = bytes) Abi.gtk_clipboard_set_text(Handle, (IntPtr)p, bytes.Length - 1);
    }

    internal string? WaitForText()
    {
        var text = Abi.gtk_clipboard_wait_for_text(Handle);
        try { return Utf8.Read(text); }
        finally { Abi.g_free(text); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TargetEntry
    {
        internal IntPtr Target;
        internal uint Flags, Info;
    }

#if NET7_0_OR_GREATER
    private static readonly IntPtr GetPointer = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, IntPtr, void>)&Supply;
    private static readonly IntPtr ClearPointer = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&Clear;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#else
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void GetFunc(IntPtr clipboard, IntPtr selection, uint info, IntPtr data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void ClearFunc(IntPtr clipboard, IntPtr data);
    private static readonly GetFunc GetRoot = Supply;
    private static readonly ClearFunc ClearRoot = Clear;
    private static readonly IntPtr GetPointer = Marshal.GetFunctionPointerForDelegate(GetRoot);
    private static readonly IntPtr ClearPointer = Marshal.GetFunctionPointerForDelegate(ClearRoot);
#endif
    private static void Supply(IntPtr clipboard, IntPtr selection, uint info, IntPtr data)
    {
        try
        {
            if (!Offers.TryGetValue(data, out var offer)) return;
            var bytes = offer.Read(info);
            var target = Abi.gtk_selection_data_get_target(selection);
            fixed (byte* p = bytes) Abi.gtk_selection_data_set(selection, target, 8, (IntPtr)p, bytes.Length);
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
    }

#if NET7_0_OR_GREATER
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
#endif
    private static void Clear(IntPtr clipboard, IntPtr data)
    {
        try { Release(data); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
    }

    // GTK invokes both callbacks on its owning main context. Every offer has a
    // distinct GObject identity, independent of MIME bytes or X11 target names.
    private static readonly System.Collections.Generic.Dictionary<IntPtr, (Func<uint, byte[]> Read, Action? Lost)> Offers = new();
    private static void Release(IntPtr owner)
    {
        if (!Offers.TryGetValue(owner, out var item)) return;
        Offers.Remove(owner);
        try { item.Lost?.Invoke(); }
        finally { Abi.g_object_unref(owner); }
    }
    internal static bool IsPublished(IntPtr token) => Offers.ContainsKey(token);
    internal IntPtr Owner => Abi.gtk_clipboard_get_owner(Handle);
    internal void ClearContent() => Abi.gtk_clipboard_clear(Handle);
    internal bool Offer(string[] names, Func<uint, byte[]> read) => Offer(names, read, null, out _);
    internal bool Offer(string[] names, Func<uint, byte[]> read, Action? lost, out IntPtr owner, bool useData = false)
    {
        var entries = new TargetEntry[names.Length];
        var pins = new GCHandle[names.Length];
        try
        {
            for (int i = 0; i < entries.Length; i++)
            {
                pins[i] = GCHandle.Alloc(Utf8.Terminated(names[i]), GCHandleType.Pinned);
                entries[i] = new TargetEntry { Target = pins[i].AddrOfPinnedObject(), Info = (uint)i };
            }
            owner = Abi.g_object_new_with_properties(Abi.g_object_get_type(), 0, IntPtr.Zero, IntPtr.Zero);
            if (owner == IntPtr.Zero) return false;
            Offers.Add(owner, (read, lost));
            bool accepted = false;
            try
            {
                fixed (TargetEntry* p = entries)
                    accepted = (useData
                        ? Abi.gtk_clipboard_set_with_data(Handle, (IntPtr)p, (uint)entries.Length, GetPointer, ClearPointer, owner)
                        : Abi.gtk_clipboard_set_with_owner(Handle, (IntPtr)p, (uint)entries.Length, GetPointer, ClearPointer, owner)) != 0;
                return accepted;
            }
            finally { if (!accepted) Release(owner); }
        }
        finally { foreach (var pin in pins) if (pin.IsAllocated) pin.Free(); }
    }

    internal void Request(string name, int limit, Action<int, byte[]> received, Action<Exception> failed)
    {
        var atom = Atom(name);
        var token = Callbacks.Retain(new Callbacks.Operation((_, selection) =>
        {
            int length = Abi.gtk_selection_data_get_length(selection);
            byte[] bytes = Array.Empty<byte>();
            if (length > 0 && length <= limit)
            {
                bytes = new byte[length];
                Marshal.Copy(Abi.gtk_selection_data_get_data(selection), bytes, 0, length);
            }
            received(length, bytes);
        }, failed));
        // May complete inline. AsyncReady consumes the token, even on a negative length.
        try { Abi.gtk_clipboard_request_contents(Handle, atom, Callbacks.AsyncReady, token); }
        catch { GCHandle.FromIntPtr(token).Free(); throw; }
    }
}
