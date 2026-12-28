using System;

namespace MicroSugar.Mxui.GTK.Native.Gtk;

public sealed unsafe partial class Entry
{
    internal bool IsEditable
    {
        get => Abi.gtk_editable_get_editable(Handle) != 0;
        set => Abi.gtk_editable_set_editable(Handle, value ? 1 : 0);
    }
    internal int InputPurpose
    {
        get => Abi.gtk_entry_get_input_purpose(Handle);
        set => Abi.gtk_entry_set_input_purpose(Handle, value);
    }
    internal int InputHints
    {
        get => Abi.gtk_entry_get_input_hints(Handle);
        set => Abi.gtk_entry_set_input_hints(Handle, value);
    }
    internal bool Visibility
    {
        get => Abi.gtk_entry_get_visibility(Handle) != 0;
        set => Abi.gtk_entry_set_visibility(Handle, value ? 1 : 0);
    }
    internal int MaxLength
    {
        get => Abi.gtk_entry_get_max_length(Handle);
        set => Abi.gtk_entry_set_max_length(Handle, value);
    }
    internal float Xalign
    {
        get => Abi.gtk_entry_get_alignment(Handle);
        set => Abi.gtk_entry_set_alignment(Handle, value);
    }
    internal int Position
    {
        get => Abi.gtk_editable_get_position(Handle);
        set => Abi.gtk_editable_set_position(Handle, value);
    }

    internal bool GetSelectionBounds(out int start, out int end)
    {
        int a = 0, b = 0;
        bool selected = Abi.gtk_editable_get_selection_bounds(Handle, (IntPtr)(&a), (IntPtr)(&b)) != 0;
        start = a;
        end = b;
        return selected;
    }

    internal void SelectRegion(int start, int end) => Abi.gtk_editable_select_region(Handle, start, end);
    internal void DeleteSelection() => Abi.gtk_editable_delete_selection(Handle);

    internal void InsertText(string text, ref int position)
    {
        // GTK takes the length in bytes but updates the position in Unicode characters.
        var bytes = Utf8.Terminated(text);
        fixed (byte* p = bytes)
        fixed (int* index = &position)
            Abi.gtk_editable_insert_text(Handle, (IntPtr)p, bytes.Length - 1, (IntPtr)index);
    }

    internal void CopyClipboard() => Abi.gtk_editable_copy_clipboard(Handle);
    internal void CutClipboard() => Abi.gtk_editable_cut_clipboard(Handle);
    internal void PasteClipboard() => Abi.gtk_editable_paste_clipboard(Handle);
}

public sealed unsafe partial class Label
{
    internal float Xalign
    {
        get => Abi.gtk_label_get_xalign(Handle);
        set => Abi.gtk_label_set_xalign(Handle, value);
    }
    internal bool Wrap
    {
        get => Abi.gtk_label_get_line_wrap(Handle) != 0;
        set => Abi.gtk_label_set_line_wrap(Handle, value ? 1 : 0);
    }
    internal int LineWrapMode
    {
        get => Abi.gtk_label_get_line_wrap_mode(Handle);
        set => Abi.gtk_label_set_line_wrap_mode(Handle, value);
    }
    internal int Ellipsize
    {
        get => Abi.gtk_label_get_ellipsize(Handle);
        set => Abi.gtk_label_set_ellipsize(Handle, value);
    }
    internal int Lines
    {
        get => Abi.gtk_label_get_lines(Handle);
        set => Abi.gtk_label_set_lines(Handle, value);
    }
}
