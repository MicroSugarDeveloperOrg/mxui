using System;

namespace MicroSugar.Mxui.GTK.Native;

internal static unsafe class FileMetadata
{
    // GFile and GFileInfo each return a full reference. Missing files are
    // normal in save dialogs. Never turn an absent size into a zero-byte file.
    internal static void Read(string path, out long? size, out string? mimeType)
    {
        size = null;
        mimeType = null;
        IntPtr file;
        fixed (byte* name = Utf8.Terminated(path))
            file = Abi.g_file_new_for_path((IntPtr)name);
        if (file == IntPtr.Zero) return;
        IntPtr info = IntPtr.Zero;
        try
        {
            IntPtr error = IntPtr.Zero;
            fixed (byte* fields = Utf8.Terminated("standard::type,standard::size,standard::content-type"))
                info = Abi.g_file_query_info(file, (IntPtr)fields, 0, IntPtr.Zero, (IntPtr)(&error));
            if (Callbacks.TakeError(ref error) != null || info == IntPtr.Zero ||
                Abi.g_file_info_get_file_type(info) == 2) return; // G_FILE_TYPE_DIRECTORY
            fixed (byte* key = Utf8.Terminated("standard::size"))
                if (Abi.g_file_info_has_attribute(info, (IntPtr)key) != 0)
                    size = Abi.g_file_info_get_size(info);
            var type = Abi.g_file_info_get_content_type(info);
            if (type == IntPtr.Zero || *(byte*)type == 0 || Abi.g_content_type_is_unknown(type) != 0) return;
            var mime = Abi.g_content_type_get_mime_type(type);
            try { mimeType = Utf8.Read(mime); }
            finally { Abi.g_free(mime); }
        }
        finally
        {
            if (info != IntPtr.Zero) Abi.g_object_unref(info);
            Abi.g_object_unref(file);
        }
    }
}
