using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Native.Gtk;

internal enum FileChooserAction { Open, Save, SelectFolder }

// Build the description before allocating the floating GtkFileFilter. A filter
// with no supported patterns may be discarded by the mapper.
internal sealed class FileFilter
{
    internal string Name { get; set; } = string.Empty;
    internal readonly List<string> Patterns = new();
    internal readonly List<string> MimeTypes = new();
    internal void AddPattern(string value) => Patterns.Add(value);
    internal void AddMimeType(string value) => MimeTypes.Add(value);
}

/// <summary>GTK3 native file picker. The platform owns the dialog until disconnect.</summary>
public sealed unsafe class FileChooserNative : IDisposable
{
    private IntPtr dialog;

    internal FileChooserNative(IntPtr parent, FileChooserAction action, string? acceptLabel)
    {
        GtkThread.Check();
        fixed (byte* label = acceptLabel == null ? null : Utf8.Terminated(acceptLabel))
            dialog = Abi.gtk_file_chooser_native_new(IntPtr.Zero, parent, (int)action, (IntPtr)label, IntPtr.Zero);
        if (dialog == IntPtr.Zero) throw new InvalidOperationException("Cannot create GTK file chooser.");
        Abi.gtk_native_dialog_set_modal(dialog, 1);
    }

    public IntPtr Handle
    {
        get
        {
            GtkThread.Check();
            return dialog != IntPtr.Zero ? dialog : throw new ObjectDisposedException(nameof(FileChooserNative));
        }
    }

    internal int Run() => Abi.gtk_native_dialog_run(Handle);
    internal FileChooserAction Action => (FileChooserAction)Abi.gtk_file_chooser_get_action(Handle);
    internal bool SelectMultiple { set => Abi.gtk_file_chooser_set_select_multiple(Handle, value ? 1 : 0); }
    internal string? Title
    {
        set
        {
            fixed (byte* p = value == null ? null : Utf8.Terminated(value))
                Abi.gtk_native_dialog_set_title(Handle, (IntPtr)p);
        }
    }
    internal string CurrentName
    {
        set { fixed (byte* p = Utf8.Terminated(value)) Abi.gtk_file_chooser_set_current_name(Handle, (IntPtr)p); }
    }
    internal void SetCurrentFolder(string path)
    {
        fixed (byte* p = Utf8.Terminated(path)) Abi.gtk_file_chooser_set_current_folder(Handle, (IntPtr)p);
    }

    internal string? Filename
    {
        get
        {
            var value = Abi.gtk_file_chooser_get_filename(Handle);
            try { return Utf8.Read(value); }
            finally { Abi.g_free(value); }
        }
    }

    private static IntPtr Next(IntPtr node) => Marshal.ReadIntPtr(node, IntPtr.Size);

    internal string[] Filenames
    {
        get
        {
            var result = new List<string>();
            var list = Abi.gtk_file_chooser_get_filenames(Handle);
            try
            {
                for (var node = list; node != IntPtr.Zero; node = Next(node))
                    if (Utf8.Read(Marshal.ReadIntPtr(node)) is string path) result.Add(path);
                return result.ToArray();
            }
            finally
            {
                for (var node = list; node != IntPtr.Zero; node = Next(node))
                    Abi.g_free(Marshal.ReadIntPtr(node));
                Abi.g_slist_free(list);
            }
        }
    }

    internal void ClearFilters()
    {
        // The list belongs to us, but its elements belong to the chooser.
        var list = Abi.gtk_file_chooser_list_filters(Handle);
        try
        {
            for (var node = list; node != IntPtr.Zero; node = Next(node))
                Abi.gtk_file_chooser_remove_filter(Handle, Marshal.ReadIntPtr(node));
        }
        finally { Abi.g_slist_free(list); }
    }

    internal void AddFilter(FileFilter description)
    {
        var chooser = Handle;
        var filter = Abi.gtk_file_filter_new();
        try
        {
            fixed (byte* p = Utf8.Terminated(description.Name))
                Abi.gtk_file_filter_set_name(filter, (IntPtr)p);
            foreach (var pattern in description.Patterns)
                fixed (byte* p = Utf8.Terminated(pattern))
                    Abi.gtk_file_filter_add_pattern(filter, (IntPtr)p);
            foreach (var mime in description.MimeTypes)
                fixed (byte* p = Utf8.Terminated(mime))
                    Abi.gtk_file_filter_add_mime_type(filter, (IntPtr)p);
            Abi.gtk_file_chooser_add_filter(chooser, filter); // takes the floating reference
            filter = IntPtr.Zero;
        }
        finally { if (filter != IntPtr.Zero) Abi.g_object_unref(filter); }
    }

    public void Dispose()
    {
        GtkThread.Check();
        if (dialog != IntPtr.Zero) Abi.g_object_unref(dialog);
        dialog = IntPtr.Zero;
    }
}
