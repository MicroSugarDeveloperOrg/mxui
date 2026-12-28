using System;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Native;

internal sealed unsafe class DragTargets : IDisposable
{
    internal const int Copy = 1 << 1;
    private IntPtr list;

    internal DragTargets(string[] formats, bool addText)
    {
        GtkThread.Check();
        list = Abi.gtk_target_list_new(IntPtr.Zero, 0);
        if (list == IntPtr.Zero) throw new InvalidOperationException("Failed to create GTK target list.");
        try
        {
            for (int i = 0; i < formats.Length; i++) Add(formats[i], (uint)i);
            if (addText) Add("UTF8_STRING", (uint)formats.Length);
        }
        catch { Dispose(); throw; }
    }

    private void Add(string name, uint info)
    {
        fixed (byte* p = Utf8.Terminated(name))
            Abi.gtk_target_list_add(list, Abi.gdk_atom_intern((IntPtr)p, 0), 0, info);
    }

    internal void Install(IntPtr widget)
    {
        // HIGHLIGHT only. The bridge supplies motion feedback and completes drop.
        Abi.gtk_drag_dest_set(widget, 2, IntPtr.Zero, 0, Copy | 4 | 8);
        Abi.gtk_drag_dest_set_target_list(widget, list);
    }

    internal IntPtr Begin(IntPtr widget, IntPtr motionEvent, int x, int y)
        => Abi.gtk_drag_begin_with_coordinates(widget, list, Copy, 1, motionEvent, x, y);

    public void Dispose()
    {
        if (list != IntPtr.Zero) Abi.gtk_target_list_unref(list);
        list = IntPtr.Zero;
    }

    internal static string? Name(IntPtr atom) =>
        atom == IntPtr.Zero ? null : TakeString(Abi.gdk_atom_name(atom));

    internal static string? TakeString(IntPtr text)
    {
        try { return Utf8.Read(text); }
        finally { Abi.g_free(text); }
    }

    internal static IntPtr[] Offered(IntPtr context)
    {
        // GDK owns the GList and its interned atoms. Copy only the handles.
        var result = new System.Collections.Generic.List<IntPtr>();
        for (var p = (IntPtr*)Abi.gdk_drag_context_list_targets(context); p != null; p = (IntPtr*)p[1])
            result.Add(p[0]);
        return result.ToArray();
    }
}

internal readonly unsafe struct Selection
{
    private readonly IntPtr data;
    internal Selection(IntPtr data) => this.data = data;
    internal int Length => Abi.gtk_selection_data_get_length(data);
    internal IntPtr Target => Abi.gtk_selection_data_get_target(data);
    internal string? Text => DragTargets.TakeString(Abi.gtk_selection_data_get_text(data));
    internal byte[] Data
    {
        get
        {
            int length = Length;
            if (length <= 0) return Array.Empty<byte>();
            var bytes = new byte[length];
            Marshal.Copy(Abi.gtk_selection_data_get_data(data), bytes, 0, length);
            return bytes;
        }
    }

    internal void Set(byte[] bytes)
    {
        fixed (byte* p = bytes) Abi.gtk_selection_data_set(data, Target, 8, (IntPtr)p, bytes.Length);
    }
}
