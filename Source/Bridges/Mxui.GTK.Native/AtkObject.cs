using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace MicroSugar.Mxui.GTK.Native.Atk;

// ATK clients can keep native references after detachment. Once a peer is
// released its vfuncs return empty results and cannot reach the scene.
internal abstract unsafe partial class Object : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Query { internal UIntPtr Type; internal IntPtr Name; internal uint ClassSize, InstanceSize; }

    private static readonly Dictionary<IntPtr, WeakReference<Object>> Peers = new();
    private static readonly Dictionary<int, UIntPtr> Types = new();
    internal IntPtr Handle { get; private set; }

    protected Object(bool root = false)
    {
        GtkThread.Check();
        var flags = root ? 0 : 1 | (this is IText ? 2 : 0) | (this is ISelection ? 4 : 0) | (this is IValue ? 8 : 0);
        if (!Types.TryGetValue(flags, out var type))
        {
            var parent = root ? Abi.gtk_accessible_get_type() : Abi.atk_object_get_type();
            Query info;
            Abi.g_type_query(parent, (IntPtr)(&info));
            fixed (byte* name = Utf8.Terminated("MxuiGtk3Accessible" + flags))
                type = Abi.g_type_register_static_simple(parent, (IntPtr)name, info.ClassSize, InitObjectPtr, info.InstanceSize, IntPtr.Zero, 0);
            if (type == UIntPtr.Zero) throw new InvalidOperationException("Cannot register GTK3 accessible.");
            if (!root)
            {
                Add(type, Abi.atk_action_get_type(), InitActionPtr);
                Add(type, Abi.atk_component_get_type(), InitComponentPtr);
            }
            if (this is IText)
            {
                Add(type, Abi.atk_text_get_type(), InitTextPtr);
                Add(type, Abi.atk_editable_text_get_type(), InitEditableTextPtr);
            }
            if (this is ISelection) Add(type, Abi.atk_selection_get_type(), InitSelectionPtr);
            if (this is IValue) Add(type, Abi.atk_value_get_type(), InitValuePtr);
            Types.Add(flags, type);
        }
        Handle = Abi.g_object_new_with_properties(type, 0, IntPtr.Zero, IntPtr.Zero);
        if (Handle == IntPtr.Zero) throw new InvalidOperationException("Cannot create GTK3 accessible.");
        Peers.Add(Handle, new WeakReference<Object>(this));
    }

    private static void Add(UIntPtr type, UIntPtr contract, IntPtr init)
    {
        IntPtr* info = stackalloc IntPtr[3] { init, IntPtr.Zero, IntPtr.Zero };
        Abi.g_type_add_interface_static(type, contract, (IntPtr)info);
    }

    private static Object? Resolve(IntPtr handle) =>
        Peers.TryGetValue(handle, out var weak) && weak.TryGetTarget(out var target) ? target : null;

    private static void Report(Exception error) => System.Diagnostics.Trace.TraceError(error.ToString());
    private static IntPtr Reference(Object? obj) => obj is null || obj.Handle == IntPtr.Zero ? IntPtr.Zero : Abi.g_object_ref(obj.Handle);
    private static IntPtr Copy(string text)
    {
        fixed (byte* bytes = Utf8.Terminated(text)) return Abi.g_strdup((IntPtr)bytes);
    }
    // Action names come from a closed set of constants. ATK borrows these strings.
    private static IntPtr Intern(string text)
    {
        fixed (byte* bytes = Utf8.Terminated(text)) return Abi.g_intern_string((IntPtr)bytes);
    }
    private static void Write(IntPtr destination, int value)
    {
        if (destination != IntPtr.Zero) *(int*)destination = value;
    }
    private static IntPtr Slice(string text, int start, int end, IntPtr left, IntPtr right)
    {
        Write(left, start);
        Write(right, end);
        return Copy(text);
    }
    private static uint Character(IText peer, int index)
    {
        var text = peer.GetText(index, index + 1);
        if (text.Length == 0) return 0;
        return char.IsSurrogatePair(text, 0) ? (uint)char.ConvertToUtf32(text, 0) : text[0];
    }
    private static void Insert(IEditableText peer, IntPtr value, int length, IntPtr position)
    {
        if (value == IntPtr.Zero || position == IntPtr.Zero) return;
        var text = length < 0 ? Utf8.Read(value) : Encoding.UTF8.GetString((byte*)value, length);
        peer.InsertText(text ?? string.Empty, ref *(int*)position);
    }
    private static void Extents(IComponent peer, IntPtr x, IntPtr y, IntPtr w, IntPtr h, int coord)
    {
        peer.GetExtents(out int left, out int top, out int width, out int height, (CoordType)coord);
        Write(x, left); Write(y, top); Write(w, width); Write(h, height);
    }
    private static void SetDouble(IntPtr slot, double value)
    {
        if (slot == IntPtr.Zero) return;
        if (*(UIntPtr*)slot != UIntPtr.Zero) Abi.g_value_unset(slot);
        Abi.g_value_init(slot, (UIntPtr)60u);
        Abi.g_value_set_double(slot, value);
    }

    internal string Name { set { fixed (byte* bytes = Utf8.Terminated(value)) Abi.atk_object_set_name(Handle, (IntPtr)bytes); } }
    internal string Description { set { fixed (byte* bytes = Utf8.Terminated(value)) Abi.atk_object_set_description(Handle, (IntPtr)bytes); } }
    internal Role Role { set => Abi.atk_object_set_role(Handle, (int)value); }
    internal Object? Parent { set => Abi.atk_object_set_parent(Handle, value?.Handle ?? IntPtr.Zero); }
    internal void NotifyStateChange(StateType state, bool enabled) => Abi.atk_object_notify_state_change(Handle, (UIntPtr)(uint)state, enabled ? 1 : 0);
    protected abstract int OnGetNChildren();
    protected abstract Object OnRefChild(int index);
    protected virtual StateSet OnRefStateSet() => new(Abi.atk_state_set_new());

    public void Dispose()
    {
        GtkThread.Check();
        var handle = Handle;
        if (handle == IntPtr.Zero) return;
        Handle = IntPtr.Zero;
        Peers.Remove(handle);
        Abi.g_object_unref(handle);
    }
}

internal readonly struct StateSet(IntPtr handle)
{
    internal IntPtr Handle => handle;
    internal void AddState(StateType state) => Abi.atk_state_set_add_state(handle, (int)state);
    internal void RemoveState(StateType state) => Abi.atk_state_set_remove_state(handle, (int)state);
}
