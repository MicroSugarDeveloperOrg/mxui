using System;

namespace MicroSugar.Mxui.GTK.Native.Gtk;

// The IM context outlives unrealize. Its client window and callbacks do not.
internal sealed unsafe class InputContext : IDisposable
{
    private IntPtr handle;
    private Action<string>? committed, updated;
    private Action? started, ended;
    private UIntPtr commit, start, changed, end;
    internal IntPtr Handle => handle != IntPtr.Zero ? handle : throw new ObjectDisposedException(nameof(InputContext));

    internal InputContext()
    {
        GtkThread.Initialize();
        handle = Abi.gtk_im_multicontext_new();
        if (handle == IntPtr.Zero) throw new InvalidOperationException("Cannot create GTK input context.");
        Abi.gtk_im_context_set_use_preedit(handle, 1);
    }

    internal string ContextId
    {
        set { fixed (byte* p = Utf8.Terminated(value)) Abi.gtk_im_multicontext_set_context_id(Handle, (IntPtr)p); }
    }

    internal void Connect(IntPtr client, Action<string> onCommit, Action onStart, Action<string> onChanged, Action onEnd)
    {
        static void Error(Exception error) => System.Diagnostics.Trace.TraceError(error.ToString());
        committed = onCommit;
        started = onStart;
        updated = onChanged;
        ended = onEnd;
        var weak = new WeakReference<InputContext>(this);
        Abi.gtk_im_context_set_client_window(Handle, client);
        try
        {
            commit = Callbacks.ConnectWithArgument(Handle, "commit",
                new Callbacks.Operation((_, text) => { if (weak.TryGetTarget(out var t)) t.committed?.Invoke(Utf8.Read(text) ?? string.Empty); }, Error), after: true);
            changed = Callbacks.ConnectSimple(Handle, "preedit-changed",
                new Callbacks.Operation((_, _) => { if (weak.TryGetTarget(out var t)) t.updated?.Invoke(t.ReadPreedit()); }, Error), after: true);
            start = Callbacks.ConnectSimple(Handle, "preedit-start",
                new Callbacks.Operation((_, _) => { if (weak.TryGetTarget(out var t)) t.started?.Invoke(); }, Error), after: true);
            end = Callbacks.ConnectSimple(Handle, "preedit-end",
                new Callbacks.Operation((_, _) => { if (weak.TryGetTarget(out var t)) t.ended?.Invoke(); }, Error), after: true);
        }
        catch
        {
            Disconnect();
            ClearClient();
            throw;
        }
    }

    private string ReadPreedit()
    {
        IntPtr text = IntPtr.Zero;
        Abi.gtk_im_context_get_preedit_string(Handle, (IntPtr)(&text), IntPtr.Zero, IntPtr.Zero);
        try { return Utf8.Read(text) ?? string.Empty; }
        finally { Abi.g_free(text); }
    }

    internal void Disconnect()
    {
        committed = updated = null;
        started = ended = null;
        Remove(ref commit);
        Remove(ref changed);
        Remove(ref start);
        Remove(ref end);
    }

    private void Remove(ref UIntPtr id)
    {
        if (id != UIntPtr.Zero && Abi.g_signal_handler_is_connected(Handle, id) != 0)
            Abi.g_signal_handler_disconnect(Handle, id);
        id = UIntPtr.Zero;
    }

    internal void ClearClient() => Abi.gtk_im_context_set_client_window(Handle, IntPtr.Zero);
    internal void FocusIn() => Abi.gtk_im_context_focus_in(Handle);
    internal void FocusOut() => Abi.gtk_im_context_focus_out(Handle);
    internal void Reset() => Abi.gtk_im_context_reset(Handle);
    internal bool FilterKeypress(IntPtr key) => Abi.gtk_im_context_filter_keypress(Handle, key) != 0;

    internal void SetCursor(int x, int y, int width, int height)
    {
        int* rect = stackalloc int[4] { x, y, width, height };
        Abi.gtk_im_context_set_cursor_location(Handle, (IntPtr)rect);
    }

    internal void SetPurpose(int purpose) => SetProperty(false, purpose);
    internal void SetAutomaticKeyboard(bool automatic) => SetProperty(true, automatic ? 0 : 128);

    private void SetProperty(bool hints, int requested)
    {
        ulong* storage = stackalloc ulong[3] { 0, 0, 0 };
        var value = Abi.g_value_init((IntPtr)storage, hints ? Abi.gtk_input_hints_get_type() : Abi.gtk_input_purpose_get_type());
        try
        {
            fixed (byte* key = Utf8.Terminated(hints ? "input-hints" : "input-purpose"))
            {
                Abi.g_object_get_property(Handle, (IntPtr)key, value);
                if (hints)
                {
                    var current = Abi.g_value_get_flags(value);
                    var next = (current & ~128u) | (uint)requested;
                    if (next == current) return;
                    Abi.g_value_set_flags(value, next);
                }
                else
                {
                    if (Abi.g_value_get_enum(value) == requested) return;
                    Abi.g_value_set_enum(value, requested);
                }
                Abi.g_object_set_property(Handle, (IntPtr)key, value);
            }
        }
        finally { Abi.g_value_unset(value); }
    }

    public void Dispose()
    {
        if (handle == IntPtr.Zero) return;
        GtkThread.Check();
        Disconnect();
        Abi.g_object_unref(handle);
        handle = IntPtr.Zero;
    }
}
