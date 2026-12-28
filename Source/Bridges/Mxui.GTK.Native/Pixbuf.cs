using System;
using System.IO;

namespace MicroSugar.Mxui.GTK.Native;

internal sealed unsafe class Pixbuf : IDisposable
{
    private IntPtr handle;
    internal IntPtr Handle => handle != IntPtr.Zero ? handle : throw new ObjectDisposedException(nameof(Pixbuf));
    internal int Width => Abi.gdk_pixbuf_get_width(Handle);
    internal int Height => Abi.gdk_pixbuf_get_height(Handle);
    internal int Rowstride => Abi.gdk_pixbuf_get_rowstride(Handle);
    internal IntPtr Pixels => Abi.gdk_pixbuf_get_pixels(Handle);

    public void Dispose()
    {
        var owned = handle;
        handle = IntPtr.Zero;
        if (owned != IntPtr.Zero) Abi.g_object_unref(owned);
    }

    internal Pixbuf(int width, int height)
    {
        handle = Abi.gdk_pixbuf_new(0, 1, 8, width, height);
        if (handle == IntPtr.Zero) throw new InvalidOperationException("Could not allocate RGBA pixbuf.");
    }

    internal Pixbuf(string path)
    {
        IntPtr error = IntPtr.Zero;
        fixed (byte* name = Utf8.Terminated(path))
            handle = Abi.gdk_pixbuf_new_from_file((IntPtr)name, (IntPtr)(&error));
        if (handle == IntPtr.Zero) throw new IOException(Callbacks.TakeError(ref error));
    }

    internal Pixbuf(Stream input)
    {
        var loader = Abi.gdk_pixbuf_loader_new();
        if (loader == IntPtr.Zero) throw new InvalidOperationException("Could not create image loader.");
        bool closed = false;
        IntPtr error = IntPtr.Zero;
        try
        {
            var buffer = new byte[16384];
            int n;
            while ((n = input.Read(buffer, 0, buffer.Length)) != 0)
            {
                fixed (byte* data = buffer)
                    if (Abi.gdk_pixbuf_loader_write(loader, (IntPtr)data, (UIntPtr)(uint)n, (IntPtr)(&error)) == 0)
                        throw new InvalidDataException(Callbacks.TakeError(ref error));
            }
            closed = true;
            if (Abi.gdk_pixbuf_loader_close(loader, (IntPtr)(&error)) == 0)
                throw new InvalidDataException(Callbacks.TakeError(ref error));
            var pixels = Abi.gdk_pixbuf_loader_get_pixbuf(loader);
            if (pixels == IntPtr.Zero) throw new InvalidDataException("Image loader returned no pixels.");
            // Borrowed until the loader is released. Own a separate reference.
            handle = Abi.g_object_ref(pixels);
        }
        finally
        {
            if (!closed) Abi.gdk_pixbuf_loader_close(loader, IntPtr.Zero);
            Abi.g_object_unref(loader);
        }
    }

    internal static void SetWindowIcon(IntPtr window, string path)
    {
        IntPtr error = IntPtr.Zero;
        fixed (byte* name = Utf8.Terminated(path))
            if (Abi.gtk_window_set_icon_from_file(window, (IntPtr)name, (IntPtr)(&error)) == 0)
                throw new IOException(Callbacks.TakeError(ref error));
    }
}
